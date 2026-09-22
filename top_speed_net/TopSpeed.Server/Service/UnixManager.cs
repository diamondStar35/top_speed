using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using TopSpeed.Localization;
using TopSpeed.Server.Control;

namespace TopSpeed.Server.Service
{
    /// <summary>
    /// Installs this folder's server with systemd or launchd, when it is run as root and not
    /// otherwise.
    ///
    /// There is one way to do this and it is sudo. An earlier version had a second: without root
    /// it wrote the unit beside the server along with a script that installed it, so nothing had
    /// to be retyped. That was removed, because running a script it had just written is exactly
    /// as much work as running the server again with a flag, and it cost two files appearing in
    /// the folder, a naming rule for them, their own quoting, and five sentences explaining which
    /// to read and which to run. Everything unprivileged now does is name the command.
    /// </summary>
    internal sealed class UnixServiceManager : IServiceManager
    {
        /// <summary>
        /// What the system says about this folder's service.
        ///
        /// Neither system needs any rights for this. systemctl and launchctl both describe a
        /// service to whoever asks, so a server nobody elevated can still say where things stand.
        ///
        /// Registration is read from the file rather than from the manager. It is the same
        /// question with a cheaper answer, it needs no process, and it tells an unloaded unit
        /// apart from a missing one, which "is-enabled" alone reports as a failure either way.
        /// </summary>
        public ServiceStatus Query(string directory)
        {
            var name = UnitNameFor(directory);

            if (OperatingSystem.IsMacOS())
            {
                if (!File.Exists(SystemUnitPath(name)))
                    return new ServiceStatus(ServiceInstallState.NotInstalled, name, false);

                // The job always starts with the machine: the file says so, and launchd reads it
                // on the way up whether or not somebody has stopped the service since.
                return new ServiceStatus(
                    IsLoaded(name, out var description) && LaunchdSaysRunning(description)
                        ? ServiceInstallState.Running
                        : ServiceInstallState.Stopped,
                    name,
                    true);
            }

            // The documented test for systemd being the thing that booted this machine. Without
            // it systemctl either is not there or answers for nothing, and every reading below
            // would be an invention.
            if (!Directory.Exists("/run/systemd/system"))
                return new ServiceStatus(ServiceInstallState.Unsupported, name, false);

            if (!File.Exists(SystemUnitPath(name)))
                return new ServiceStatus(ServiceInstallState.NotInstalled, name, false);

            // Read by what they print, not only by whether they succeeded. The exit code is
            // enough for is-active and misleading for is-enabled: a unit that is "static",
            // "indirect" or "enabled-runtime" all report success while none of them means the
            // thing being asked, which is whether this comes back on its own after a reboot.
            // Only the word "enabled" means that.
            var running = Run(ManagerProgram(), new[] { "is-active", name }, out var activeText)
                && string.Equals(activeText.Trim(), "active", StringComparison.Ordinal);

            var enabled = Run(ManagerProgram(), new[] { "is-enabled", name }, out var enabledText)
                && string.Equals(enabledText.Trim(), "enabled", StringComparison.Ordinal);

            return new ServiceStatus(
                running ? ServiceInstallState.Running : ServiceInstallState.Stopped,
                name,
                enabled);
        }

        public ServiceActionResult Install(string directory, bool startAutomatically)
        {
            if (ServiceIdentity.IsProtectedLocation(directory, out var location))
            {
                return ServiceActionResult.Failed(LocalizationService.Format(
                    LocalizationService.Mark("This server cannot be installed as a service from {0}. The server updates itself in place, so it must run from a folder it can write to, and giving a service write access inside a protected location would let anything that can write there run as that service later. Move the server folder somewhere else, such as a folder you created yourself, and install it from there."),
                    location ?? string.Empty));
            }

            if (CannotBegin(directory, ServiceAction.Install, out var refusal))
                return refusal;

            try
            {
                return InstallNow(directory);
            }
            catch (IOException ex)
            {
                return ServiceActionResult.Failed(ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                return ServiceActionResult.Failed(ex.Message);
            }
        }

        public ServiceActionResult Uninstall(string directory)
        {
            if (CannotBegin(directory, ServiceAction.Uninstall, out var refusal))
                return refusal;

            try
            {
                return UninstallNow(directory);
            }
            catch (IOException ex)
            {
                return ServiceActionResult.Failed(ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                return ServiceActionResult.Failed(ex.Message);
            }
        }

        public ServiceActionResult Start(string directory)
        {
            if (CannotBegin(directory, ServiceAction.Start, out var refusal))
                return refusal;

            if (Query(directory).State == ServiceInstallState.Running)
            {
                return ServiceActionResult.Ok(LocalizationService.Translate(LocalizationService.Mark(
                    "The service is already running.")));
            }

            if (ControlTransport.IsServerListening(directory))
                return ServiceActionResult.Failed(FolderInUse());

            var name = UnitNameFor(directory);
            return OneCommand(
                LocalizationService.Mark("The service is running."),
                OperatingSystem.IsMacOS() ? LaunchdStart(name, IsLoaded(name, out _)) : new[] { "start", name });
        }

        public ServiceActionResult Stop(string directory)
        {
            if (CannotBegin(directory, ServiceAction.Stop, out var refusal))
                return refusal;

            var name = UnitNameFor(directory);
            if (OperatingSystem.IsMacOS())
            {
                return Unload(name, out var output)
                    ? ServiceActionResult.Ok(LocalizationService.Translate(LocalizationService.Mark("The service is stopped.")))
                    : ServiceActionResult.Failed(output);
            }

            return OneCommand(
                LocalizationService.Mark("The service is stopped."),
                new[] { "stop", name });
        }

        /// <summary>
        /// One command, because both of these systems have one. Telling somebody to stop it and
        /// then start it would be two chances to be interrupted between the halves, and neither
        /// system needs it done that way.
        /// </summary>
        public ServiceActionResult Restart(string directory)
        {
            if (CannotBegin(directory, ServiceAction.Restart, out var refusal))
                return refusal;

            if (Query(directory).State != ServiceInstallState.Running && ControlTransport.IsServerListening(directory))
                return ServiceActionResult.Failed(FolderInUse());

            var name = UnitNameFor(directory);
            return OneCommand(
                LocalizationService.Mark("The service is running."),
                OperatingSystem.IsMacOS() ? LaunchdRestart(name, IsLoaded(name, out _)) : new[] { "restart", name });
        }

        /// <summary>
        /// What stands in the way of an action before any of it is tried. Rights come last, so
        /// that nobody is sent off to get them only to be told there was nothing to do.
        ///
        /// For want of root it names this program and its own flag, rather than the systemctl or
        /// launchctl line underneath. Those differ per system and per action, and knowing them is
        /// the thing somebody came to the service command to avoid.
        /// </summary>
        private bool CannotBegin(string directory, ServiceAction action, out ServiceActionResult refusal)
        {
            var status = Query(directory);

            if (status.State == ServiceInstallState.Unsupported)
            {
                refusal = ServiceActionResult.Failed(ServiceCommands.Describe(status));
                return true;
            }

            if (action != ServiceAction.Install && !status.IsInstalled)
            {
                refusal = ServiceActionResult.Failed(LocalizationService.Translate(LocalizationService.Mark(
                    "No service is installed for this folder.")));
                return true;
            }

            // One that is installed and not running is written out again, which is how an install
            // that stopped partway is finished.
            if (action == ServiceAction.Install && status.State == ServiceInstallState.Running)
            {
                refusal = ServiceActionResult.Failed(LocalizationService.Translate(LocalizationService.Mark(
                    "A service is already installed for this folder.")));
                return true;
            }

            if (!Environment.IsPrivilegedProcess)
            {
                refusal = ServiceActionResult.Failed(ServiceCommands.RootNeeded(directory, action));
                return true;
            }

            refusal = ServiceActionResult.Ok(string.Empty);
            return false;
        }

        /// <summary>
        /// Only one server may run from a folder. Neither system would say so: both report a
        /// start as done once the process exists, and then go on starting one that finds the
        /// folder taken and leaves, over and over.
        /// </summary>
        private static string FolderInUse()
        {
            return LocalizationService.Translate(LocalizationService.Mark(
                "A server is already running from this folder, so the service cannot start as well. Stop that server first, and then start the service."));
        }

        private static ServiceActionResult OneCommand(string doneMessage, string[] arguments)
        {
            return Run(ManagerProgram(), arguments, out var output)
                ? ServiceActionResult.Ok(LocalizationService.Translate(doneMessage))
                : ServiceActionResult.Failed(output);
        }

        /// <summary>
        /// Starting on macOS depends on whether launchd still knows the job. Stopping one there
        /// means unloading it, since anything less is started straight back up, and an unloaded
        /// job cannot be kickstarted: it has to be loaded, which starts it. A loaded one is
        /// kickstarted without -k, which would kill a server that is already running.
        /// </summary>
        internal static string[] LaunchdStart(string name, bool loaded)
        {
            return loaded
                ? new[] { "kickstart", "system/" + name }
                : new[] { "bootstrap", "system", LaunchdJobPath(name) };
        }

        internal static string[] LaunchdRestart(string name, bool loaded)
        {
            return loaded
                ? new[] { "kickstart", "-k", "system/" + name }
                : LaunchdStart(name, loaded: false);
        }

        private static bool IsLoaded(string name, out string description)
        {
            return Run(ManagerProgram(), new[] { "print", "system/" + name }, out description);
        }

        /// <summary>
        /// Whether launchctl print describes a job whose process is running. The first state in
        /// it is the job's own; the ones after belong to the endpoints inside it.
        /// </summary>
        internal static bool LaunchdSaysRunning(string description)
        {
            foreach (var line in description.Split('\n'))
            {
                var text = line.Trim();
                if (text.StartsWith("state = ", StringComparison.Ordinal))
                    return string.Equals(text, "state = running", StringComparison.Ordinal);
            }

            return false;
        }

        /// <summary>
        /// Unloads a launchd job and waits for it to have gone. Judged by whether it is still
        /// there rather than by what bootout answers, which is an error both for a job that was
        /// not loaded and for one that is still shutting down.
        /// </summary>
        private static bool Unload(string name, out string output)
        {
            output = string.Empty;
            if (!IsLoaded(name, out _))
                return true;

            Run(ManagerProgram(), new[] { "bootout", "system/" + name }, out output);

            var deadline = DateTime.UtcNow + UnloadLimit;
            while (IsLoaded(name, out _))
            {
                if (DateTime.UtcNow >= deadline)
                    return false;

                Thread.Sleep(200);
            }

            return true;
        }

        private static readonly TimeSpan UnloadLimit = TimeSpan.FromSeconds(30);

        /// <summary>
        /// The whole install, root already in hand.
        ///
        /// The unit goes straight to where the system keeps them rather than beside the server
        /// first. Writing it into the server folder as root would leave a file there its owner
        /// could not later delete, and the only reason to put it there at all is so somebody can
        /// read it before agreeing, which is a step whoever typed sudo has already skipped.
        /// </summary>
        private ServiceActionResult InstallNow(string directory)
        {
            if (!TryOwningUser(directory, out var owner, out var refusal))
                return ServiceActionResult.Failed(refusal);

            var name = UnitNameFor(directory);
            var systemPath = SystemUnitPath(name);
            File.WriteAllText(systemPath, UnitTextFor(directory, owner));

            // A server already open from this folder would only be got in the way of, so the
            // service is left to start with the machine, or when somebody asks for it.
            var startNow = !ControlTransport.IsServerListening(directory);

            // Installed before and not running, so launchd may still hold what the file used to say.
            if (OperatingSystem.IsMacOS() && !Unload(name, out var unloadOutput))
                return ServiceActionResult.Failed(unloadOutput);

            foreach (var command in LoadCommands(name, systemPath, startNow))
            {
                if (!Run(ManagerProgram(), command, out var output))
                    return ServiceActionResult.Failed(output);
            }

            var installed = LocalizationService.Format(
                LocalizationService.Mark("Installed the service {0}, running as {1}. It starts with the machine."),
                name,
                owner);

            return ServiceActionResult.Ok(startNow ? installed : installed + "\n" + FolderInUse());
        }

        private ServiceActionResult UninstallNow(string directory)
        {
            var name = UnitNameFor(directory);
            var systemPath = SystemUnitPath(name);

            // Told to forget it before the file goes, and not failed over: a service already
            // unloaded, or never loaded, answers this with an error and is in exactly the state
            // being asked for. What matters is whether the registration is gone afterwards.
            if (OperatingSystem.IsMacOS())
                Unload(name, out _);
            else
                Run(ManagerProgram(), new[] { "disable", "--now", name }, out _);

            if (File.Exists(systemPath))
                File.Delete(systemPath);

            foreach (var command in ReloadCommands())
                Run(ManagerProgram(), command, out _);

            return ServiceActionResult.Ok(LocalizationService.Format(
                LocalizationService.Mark("Removed the service {0}. The server folder was left alone."),
                name));
        }

        /// <summary>
        /// The account the service is to run as.
        ///
        /// A server running as root writes root owned files into a folder whose owner then cannot
        /// update it, so the account to register is whoever owns the folder. That is asked of the
        /// system rather than inferred from how root was reached, which means an install started
        /// with su registers correctly instead of being turned away with advice to use sudo that
        /// is no use on a machine where sudo was never set up.
        ///
        /// Refused where the system names no owner, which is a folder whose files came from
        /// another machine and still carry the number of an account this one does not have. No
        /// other account can be assumed to be able to write there, and a service that cannot
        /// write to its own folder does not get as far as starting.
        /// </summary>
        private static bool TryOwningUser(string directory, out string owner, out string refusal)
        {
            owner = ServiceIdentity.OwningUserName(directory);
            refusal = string.Empty;

            if (ServiceIdentity.FolderOwner(directory) != null)
                return true;

            refusal = LocalizationService.Translate(LocalizationService.Mark(
                "The server folder belongs to an account that does not exist on this computer, so there is no account for the service to run as. Change the owner of the folder to the account that should run the server, then try again."));
            return false;
        }

        /// <summary>
        /// How long a unit waits for an update to finish before starting the server anyway, as
        /// seconds for a shell to count. One question, answered in one place: the marker itself.
        /// </summary>
        private static string MarkerWaitSeconds =>
            ((int)Updates.UpdateMarker.AssumeAbandonedAfter.TotalSeconds)
                .ToString(CultureInfo.InvariantCulture);

        private static string ManagerProgram()
        {
            return OperatingSystem.IsMacOS() ? "launchctl" : "systemctl";
        }

        private static string SystemUnitPath(string name)
        {
            return OperatingSystem.IsMacOS()
                ? LaunchdJobPath(name)
                : "/etc/systemd/system/" + name;
        }

        private static string LaunchdJobPath(string name)
        {
            return "/Library/LaunchDaemons/" + name + ".plist";
        }

        private static string[][] LoadCommands(string name, string systemPath, bool startNow)
        {
            // launchd starts a job as it loads it, and reads this folder for itself when the
            // machine starts, so one that is not to start yet is simply not loaded.
            if (OperatingSystem.IsMacOS())
            {
                return startNow
                    ? new[] { new[] { "bootstrap", "system", systemPath } }
                    : Array.Empty<string[]>();
            }

            return new[]
            {
                new[] { "daemon-reload" },
                startNow ? new[] { "enable", "--now", name } : new[] { "enable", name }
            };
        }

        private static string[][] ReloadCommands()
        {
            return OperatingSystem.IsMacOS()
                ? Array.Empty<string[]>()
                : new[] { new[] { "daemon-reload" } };
        }

        private static string UnitTextFor(string directory, string owner)
        {
            return OperatingSystem.IsMacOS()
                ? BuildLaunchdPlist(directory, owner)
                : BuildSystemdUnit(directory, owner);
        }

        private static bool Run(string program, string[] arguments, out string output)
        {
            var info = new ProcessStartInfo
            {
                FileName = program,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            foreach (var argument in arguments)
                info.ArgumentList.Add(argument);

            try
            {
                using var process = Process.Start(info);
                if (process == null)
                {
                    output = program;
                    return false;
                }

                var text = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                output = string.IsNullOrWhiteSpace(text) ? program : text.Trim();
                return process.ExitCode == 0;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
            {
                output = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// The unit text, built apart from writing it so it can be checked without a machine
        /// that runs systemd. Nobody here has one, and the parts of it that matter are exactly
        /// the parts that are silently wrong if they are missing.
        /// </summary>
        public static string BuildSystemdUnit(string directory)
        {
            return BuildSystemdUnit(directory, ServiceIdentity.OwningUserName(directory));
        }

        public static string BuildSystemdUnit(string directory, string owner)
        {
            var folder = ServiceIdentity.DisplayPath(directory);

            var unit = new StringBuilder();
            unit.Append("[Unit]\n");
            unit.Append("Description=").Append(EscapeSpecifiers(ServiceIdentity.DisplayNameFor(directory))).Append('\n');
            // Not merely "network", which is satisfied before an address exists.
            unit.Append("Wants=network-online.target\n");
            unit.Append("After=network-online.target\n\n");
            unit.Append("[Service]\n");
            unit.Append("Type=simple\n");
            // Waits out an update that is still being written before the new server is started
            // on a folder that is half of each version. Run from WorkingDirectory below, so the
            // name needs no path and no quoting whatever the folder is called; the doubled
            // dollars are how a literal one survives systemd reading the line.
            //
            // Bounded, because the file is removed by the updater and an updater older than it
            // never learns to: without a limit one of those would stop the server starting at
            // all, which is far worse than the wait it costs to give up and start anyway.
            //
            // The bound is the marker's own, not a number chosen here. It used to be a minute,
            // against the five the marker says the file is worth believing, so a service could
            // start a server while an update it should have waited for was still running.
            unit.Append("ExecStartPre=/bin/sh -c 'i=0; while [ -e ")
                .Append(Updates.UpdateMarker.FileName)
                .Append(" ] && [ $$i -lt ")
                .Append(MarkerWaitSeconds)
                .Append(" ]; do sleep 1; i=$$((i+1)); done'\n");
            // The argument matters as much as the path. It tells the server something else is
            // managing it, which is what stops the updater from launching a second copy behind
            // this unit's back after an update.
            unit.Append("ExecStart=").Append(QuoteForSystemd(ServiceIdentity.ExecutablePathFor(directory))).Append(" --service\n");
            // Never quoted: this one takes the rest of its line as the path, spaces and all.
            unit.Append("WorkingDirectory=").Append(EscapeSpecifiers(folder)).Append('\n');
            // The account that owns the folder, so the server can still write its settings, its
            // log and its own updates. Nothing new is created and no password exists.
            unit.Append("User=").Append(owner).Append('\n');
            // The updater is left running when the server exits, and by default systemd clears
            // out everything still in the unit's control group at that moment, which would kill
            // it partway through replacing the folder. Only the main process is ours to stop;
            // what it left behind has work to finish.
            unit.Append("KillMode=process\n");
            // The server exits on its own to apply an update and counts on being brought back.
            unit.Append("Restart=always\n");
            // Short, because what an update needs is now waited for directly above rather than
            // guessed at here. A server that cannot start at all still stops being retried:
            // systemd gives up after five attempts this close together, which is the answer
            // wanted for a server that is broken rather than busy.
            unit.Append("RestartSec=2\n\n");
            unit.Append("[Install]\n");
            unit.Append("WantedBy=multi-user.target\n");
            return unit.ToString();
        }

        /// <summary>A path as one word of a systemd command line, whatever the folder is called.</summary>
        private static string QuoteForSystemd(string path)
        {
            return "\"" + EscapeSpecifiers(path)
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        }

        /// <summary>systemd fills in things that begin with a percent sign, so one that is meant is doubled.</summary>
        private static string EscapeSpecifiers(string value)
        {
            return value.Replace("%", "%%", StringComparison.Ordinal);
        }

        /// <summary>
        /// The job description, built apart from writing it for the same reason as the systemd
        /// one: it can be checked here, and it cannot be checked on a machine we have.
        /// </summary>
        public static string BuildLaunchdPlist(string directory)
        {
            return BuildLaunchdPlist(directory, ServiceIdentity.OwningUserName(directory));
        }

        public static string BuildLaunchdPlist(string directory, string owner)
        {
            var folder = ServiceIdentity.DisplayPath(directory);
            var label = UnitNameFor(directory);

            var plist = new StringBuilder();
            plist.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
            plist.Append("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n");
            plist.Append("<plist version=\"1.0\">\n<dict>\n");
            AppendKey(plist, "Label", label);
            // The same wait systemd runs before the server, which launchd has no separate step
            // for: it runs one program, so the wait goes in front of the server and hands over
            // to it. Handing over rather than starting it is what keeps the server the process
            // launchd is watching, instead of a shell that has outlived its one useful moment.
            //
            // The argument tells the server it is being managed, so the updater leaves starting
            // it again to launchd rather than launching a copy launchd knows nothing about.
            var start = "i=0; while [ -e " + Updates.UpdateMarker.FileName +
                " ] && [ $i -lt " + MarkerWaitSeconds + " ]; do sleep 1; i=$((i+1)); done; exec " +
                Updates.UpdateHandoff.Quote(ServiceIdentity.ExecutablePathFor(directory)) + " --service";
            plist.Append("  <key>ProgramArguments</key>\n  <array>\n    <string>/bin/sh</string>\n    <string>-c</string>\n    <string>")
                .Append(Escape(start))
                .Append("</string>\n  </array>\n");
            AppendKey(plist, "WorkingDirectory", folder);
            AppendKey(plist, "UserName", owner);
            plist.Append("  <key>RunAtLoad</key>\n  <true/>\n");
            plist.Append("  <key>KeepAlive</key>\n  <true/>\n");
            // Without it launchd kills everything the server started once the server exits, and
            // the updater is started by the server and has to outlive it. The systemd unit says
            // the same with KillMode=process.
            plist.Append("  <key>AbandonProcessGroup</key>\n  <true/>\n");
            // Launchd's own ten seconds, stated rather than relied on. It used to be raised far
            // past that to cover an update being written, which the wait in front of the server
            // now covers directly and only for as long as it actually takes.
            plist.Append("  <key>ThrottleInterval</key>\n  <integer>10</integer>\n");
            plist.Append("</dict>\n</plist>\n");
            return plist.ToString();
        }

        private static void AppendKey(StringBuilder builder, string key, string value)
        {
            builder.Append("  <key>").Append(key).Append("</key>\n  <string>").Append(Escape(value)).Append("</string>\n");
        }

        private static string Escape(string value)
        {
            return value
                .Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal);
        }

        public static string UnitNameFor(string directory)
        {
            var key = ServiceIdentity.NameFor(directory).ToLowerInvariant();
            return OperatingSystem.IsMacOS()
                ? string.Format(CultureInfo.InvariantCulture, "org.{0}", key)
                : key + ".service";
        }
    }
}
