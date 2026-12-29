using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using TopSpeed.Server.Commands;
using TopSpeed.Server.Logging;

using TopSpeed.Localization;
using TopSpeed.Runtime;
namespace TopSpeed.Server.Updates
{
    internal sealed class ServerUpdateRunner
    {
        private readonly ServerUpdateConfig _config;
        private readonly ServerUpdateService _service;
        private readonly Logger _logger;

        private int _lastProgressPercent = -1;
        private int _lastProgressLineLength;

        public ServerUpdateRunner(ServerUpdateConfig config, Logger logger)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _service = new ServerUpdateService(_config);
        }

        /// <summary>
        /// Performs the check and reports what it found without printing anything. The caller
        /// decides what to say, because the same check runs both from the command prompt with
        /// somebody watching and from the scheduler with nobody watching.
        /// </summary>
        public ServerUpdateCheckResult Check()
        {
            return _service
                .CheckAsync(ServerUpdateConfig.CurrentVersion, CancellationToken.None)
                .GetAwaiter()
                .GetResult();
        }

        /// <summary>Prints the version banner and the list of changes for an available update.</summary>
        public void WriteChangelog(ServerUpdateInfo update)
        {
            if (update == null)
                return;

            var currentVersion = ServerUpdateConfig.CurrentVersion.ToMachineString();
            ConsoleSink.WriteLineFormat(LocalizationService.Mark("A new update is available for the server. Your current server version is {0}. Available version: {1}."),
                currentVersion,
                update.VersionText);
            ConsoleSink.WriteLine(LocalizationService.Mark("Changes:"));
            if (update.Changes.Count == 0)
            {
                ConsoleSink.WriteLine(LocalizationService.Mark("No changes were listed for this update."));
                return;
            }

            for (var i = 0; i < update.Changes.Count; i++)
            {
                var change = update.Changes[i];
                if (string.IsNullOrWhiteSpace(change))
                    continue;
                ConsoleSink.WriteLine(change.Trim());
            }
        }

        /// <summary>
        /// Downloads the update and hands off to the updater, which waits for this process to
        /// exit before swapping any files. Progress is only drawn when somebody asked for the
        /// update by hand; an unattended install stays quiet.
        /// </summary>
        public bool Install(ServerUpdateInfo update, bool showProgress)
        {
            if (update == null)
                return false;

            if (showProgress)
            {
                ConsoleSink.WriteLine(LocalizationService.Mark("Downloading..."));
                ResetProgress();
            }

            var download = _service
                .DownloadAsync(
                    update,
                    AppContext.BaseDirectory,
                    showProgress ? RenderProgress : null,
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            if (showProgress)
                CompleteProgressLine();

            if (!download.IsSuccess)
            {
                var message = string.IsNullOrWhiteSpace(download.ErrorMessage)
                    ? LocalizationService.Mark("Download failed.")
                    : download.ErrorMessage;
                _logger.Warning(LocalizationService.Format(
                    LocalizationService.Mark("Server update download failed: {0}"),
                    message));
                ConsoleSink.WriteLine(message);
                return false;
            }

            return StartUpdater(download.ZipPath);
        }

        private bool StartUpdater(string zipPath)
        {
            var root = AppContext.BaseDirectory;
            var updaterPath = ResolveExecutablePath(root, _config.UpdaterEntryName);
            var legacy = false;
            if (!File.Exists(updaterPath))
            {
                updaterPath = ResolveExecutablePath(root, ServerUpdateConfig.LegacyUpdaterEntryName);
                legacy = true;
            }
            if (!File.Exists(updaterPath))
            {
                ConsoleSink.WriteLineFormat(
                    LocalizationService.Mark("Updater not found: {0}"),
                    RuntimeAssetResolver.ResolveExecutableFileName(_config.UpdaterEntryName));
                return false;
            }

            // The old updater knows nothing of services and would start the server itself,
            // beside the one the service manager starts. Every release that can run as a service
            // ships the current updater, so this is a folder somebody has removed it from.
            if (legacy && Service.ServiceRuntime.IsRunningAsService)
            {
                ConsoleSink.WriteLineFormat(
                    LocalizationService.Mark("Updater not found: {0}"),
                    RuntimeAssetResolver.ResolveExecutableFileName(_config.UpdaterEntryName));
                return false;
            }

            // A server somebody started in a terminal on Linux or macOS leaves by becoming the
            // update rather than by launching it and exiting, so that the terminal never changes
            // hands and the server that comes back can be typed at. A service does not: it has no
            // terminal to keep, and its manager is what starts it again.
            if (!OperatingSystem.IsWindows() && !Service.ServiceRuntime.IsRunningAsService)
                return PrepareHandoff(root, updaterPath, zipPath, legacy);

            // A server somebody started on Windows, in a window of its own, hands that window to a
            // script that starts it again there, rather than closing it and leaving the updater to
            // open a new one. Started before the updater, which is then told not to start the
            // server itself: if the script could not be started, the updater still does. The old
            // updater does not know that instruction, so a folder still using it keeps the old way.
            Process? windowReturn = null;
            if (OperatingSystem.IsWindows() && !Service.ServiceRuntime.IsRunningAsService && !legacy)
                windowReturn = Control.WindowsReattach.TryStartWindowReturn(root, Environment.ProcessId);

            try
            {
                var process = Process.GetCurrentProcess();
                var startInfo = new ProcessStartInfo
                {
                    FileName = updaterPath,
                    WorkingDirectory = root,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                startInfo.ArgumentList.Add("--pid");
                startInfo.ArgumentList.Add(process.Id.ToString());
                startInfo.ArgumentList.Add("--zip");
                startInfo.ArgumentList.Add(zipPath);
                startInfo.ArgumentList.Add("--dir");
                startInfo.ArgumentList.Add(root);
                startInfo.ArgumentList.Add("--game");
                startInfo.ArgumentList.Add(_config.ServerEntryName);
                if (legacy)
                {
                    startInfo.ArgumentList.Add("--skip");
                    startInfo.ArgumentList.Add(ServerUpdateConfig.LegacyUpdaterEntryName);
                }

                if (Service.ServiceRuntime.IsRunningAsService)
                {
                    // A service is started by the service manager and by nothing else. Letting
                    // the updater launch the executable would leave a server running that the
                    // manager has no idea about, sitting on the folder its own service needs,
                    // while the service itself still reads as stopped.
                    startInfo.ArgumentList.Add("--no-restart");

                    // Which leaves who asks the manager, and the platforms answer differently.
                    // systemd and launchd both start a unit again on their own when its process
                    // ends, so there the wait is all that is needed and all that is wanted.
                    // Windows does not: it only restarts a service it believes crashed, so
                    // without this the comeback is a stop dressed up as a failure and the two
                    // minute pause before the manager acts on it. The updater has the account
                    // and the folder to ask directly, and asking takes seconds.
                    //
                    // Named like the server's own option, which is what the updater runs to do
                    // it.
                    if (OperatingSystem.IsWindows())
                        startInfo.ArgumentList.Add("--service-start");
                }
                else if (windowReturn != null)
                {
                    // The script in this window starts the server again once the update is done.
                    startInfo.ArgumentList.Add("--no-restart");
                }

                var updater = Process.Start(startInfo);

                // Raised for anything that looks in the folder from here on: the units on Linux
                // and macOS wait for it before starting the server again, and a person who runs
                // the program during an update reads it and leaves rather than locking the very
                // files being replaced. Written after starting, because the id is the point and
                // it is not known before; the server has its whole shutdown still to do, so this
                // is long since on disk by the time anything can act on the server being gone.
                // A server somebody started themselves is opened again when the update finishes,
                // by the updater or by the script in its window; a service comes back with no
                // window at all. Recorded here because this is the only place that knows which of
                // the two just happened.
                if (updater == null)
                {
                    EndWindowReturn(windowReturn);
                    return true;
                }

                UpdateMarker.Raise(root, updater.Id, !Service.ServiceRuntime.IsRunningAsService);

                if (windowReturn != null)
                {
                    windowReturn.Dispose();
                    if (OperatingSystem.IsWindows())
                        Control.WindowsReattach.AnnounceWindowReturn();
                }

                return true;
            }
            catch (Exception ex)
            {
                // The script would otherwise wait for this server to exit, which it now will not
                // do for the update, and start a second copy whenever somebody next closed it.
                EndWindowReturn(windowReturn);

                // Nothing is going to replace anything, so a wait for it to finish would be five
                // minutes spent waiting for an update that never started.
                UpdateMarker.Clear(root);

                _logger.Warning(LocalizationService.Format(
                    LocalizationService.Mark("Could not launch updater: {0}"),
                    ex.Message));
                ConsoleSink.WriteLineFormat(LocalizationService.Mark("Could not launch updater: {0}"), ex.Message);
                return false;
            }
        }

        private static void EndWindowReturn(Process? windowReturn)
        {
            if (windowReturn == null)
                return;

            try
            {
                windowReturn.Kill();
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
            finally
            {
                windowReturn.Dispose();
            }
        }

        /// <summary>
        /// Arranges for this process to become the update on its way out, rather than starting
        /// anything now. Nothing is launched here: exec unwinds nothing, so it has to wait until
        /// the port, the control socket and the log have been let go of.
        ///
        /// The marker is raised against this process id, which is the one that stays alive for
        /// the whole update — first as the script, then as the server it becomes.
        /// </summary>
        private bool PrepareHandoff(string root, string updaterPath, string zipPath, bool legacy)
        {
            var serverPath = ResolveExecutablePath(root, _config.ServerEntryName);
            if (!File.Exists(serverPath))
            {
                ConsoleSink.WriteLineFormat(
                    LocalizationService.Mark("Updater not found: {0}"),
                    RuntimeAssetResolver.ResolveExecutableFileName(_config.ServerEntryName));
                return false;
            }

            UpdateHandoff.Prepare(UpdateHandoff.BuildScript(
                root,
                updaterPath,
                zipPath,
                _config.ServerEntryName,
                legacy ? ServerUpdateConfig.LegacyUpdaterEntryName : string.Empty,
                serverPath));

            UpdateMarker.RaiseForHandoff(root, Environment.ProcessId);

            // Only when the window is this server's own. Said to an attached window it was a
            // promise about a window the server does not have: that window belongs to the
            // client, which is disconnected when this process leaves and says so itself, and
            // on Linux and macOS attaches again by itself once the update is done.
            if (!Commands.CommandSessions.HasAttachedSession)
            {
                ConsoleSink.WriteLine(LocalizationService.Mark(
                    "Installing the update. This window comes back with the new server when it is done."));
            }

            return true;
        }

        private static string ResolveExecutablePath(string root, string executableStem)
        {
            return Path.Combine(root, RuntimeAssetResolver.ResolveExecutableFileName(executableStem));
        }

        private void RenderProgress(ServerDownloadProgress progress)
        {
            var percent = Math.Clamp(progress.Percent, 0, 100);
            var downloadedText = FormatBytes(progress.DownloadedBytes);
            var totalText = progress.TotalBytes > 0
                ? FormatBytes(progress.TotalBytes)
                : "?";

            if (Console.IsOutputRedirected)
            {
                // No console to redraw on, so each report is a line of its own, and every line
                // said here also reaches a window attached to this server. One per percent was a
                // hundred lines for a screen reader to sit through; one per quarter is a download
                // that can be seen to be moving, and no more than that needs saying.
                if (percent == _lastProgressPercent || (percent % 25 != 0 && percent != 100))
                    return;

                _lastProgressPercent = percent;
                ConsoleSink.WriteLine($"{percent}% {downloadedText}/{totalText}");
                return;
            }

            var barWidth = 40;
            var filled = (percent * barWidth) / 100;
            var remaining = barWidth - filled;
            var bar = $"[{new string('#', filled)}{new string('-', remaining)}]";
            var line = $"{bar} {percent,3}% {downloadedText}/{totalText}";

            try
            {
                var padded = line.PadRight(_lastProgressLineLength);
                Console.Write('\r');
                Console.Write(padded);
                _lastProgressLineLength = Math.Max(_lastProgressLineLength, padded.Length);
            }
            catch (InvalidOperationException)
            {
                ConsoleSink.WriteLine(percent.ToString(CultureInfo.InvariantCulture) + "%");
            }
            catch (IOException)
            {
                ConsoleSink.WriteLine(percent.ToString(CultureInfo.InvariantCulture) + "%");
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 0)
                bytes = 0;

            const double kilobyte = 1024d;
            const double megabyte = 1024d * 1024d;
            const double gigabyte = 1024d * 1024d * 1024d;

            if (bytes >= gigabyte)
                return LocalizationService.Format(LocalizationService.Mark("{0:0.00} GB"), bytes / gigabyte);
            if (bytes >= megabyte)
                return LocalizationService.Format(LocalizationService.Mark("{0:0.00} MB"), bytes / megabyte);
            if (bytes >= kilobyte)
                return LocalizationService.Format(LocalizationService.Mark("{0:0.00} KB"), bytes / kilobyte);
            return LocalizationService.Format(LocalizationService.Mark("{0} B"), bytes);
        }

        private void ResetProgress()
        {
            _lastProgressPercent = -1;
            _lastProgressLineLength = 0;
        }

        private void CompleteProgressLine()
        {
            if (Console.IsOutputRedirected || _lastProgressLineLength <= 0)
                return;

            try
            {
                Console.WriteLine();
            }
            catch (InvalidOperationException)
            {
            }
            catch (IOException)
            {
            }
        }
    }
}




