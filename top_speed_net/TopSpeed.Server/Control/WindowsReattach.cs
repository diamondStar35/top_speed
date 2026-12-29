using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using TopSpeed.Localization;
using TopSpeed.Runtime;
using TopSpeed.Server.Updates;

namespace TopSpeed.Server.Control
{
    /// <summary>
    /// How a window gets its server back on Windows after an update. The window is handed to a
    /// small PowerShell script that waits for the update to finish and then runs the updated
    /// program in the same window: attached again, for a window that was attached to a service
    /// or to a server in another window; or as the server itself, for the window a server
    /// somebody started was running in.
    ///
    /// This process cannot wait as itself. Windows locks the files a running program was loaded
    /// from, and the updater replaces exactly those, so the window has to have left before the
    /// first one is written. PowerShell lives in the Windows folder and holds nothing in this
    /// one. Nor can it become the script the way the Linux and macOS window does, because
    /// Windows has no exec: the script is started alongside it in the same console and this
    /// process then leaves.
    ///
    /// That only works when nothing else will start reading the keyboard once this process has
    /// gone, as when it was started from a file manager. Started from a command prompt, the
    /// prompt is waiting on this process and comes back the moment it leaves, and the script and
    /// the prompt would then both be reading what is typed. There nothing is handed over: an
    /// attached window says the server is updating and leaves, and a server's own window closes
    /// and the updater starts the server again in a new one, as both always did.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class WindowsReattach
    {
        /// <summary>
        /// How long the script waits for the update to finish before going on anyway: the point
        /// past which everything else treats the marker as abandoned.
        /// </summary>
        private static int UpdateWaitSeconds => (int)UpdateMarker.AssumeAbandonedAfter.TotalSeconds;

        /// <summary>How long to wait for the server to open its endpoint once the update is done.</summary>
        private const int ServerWaitSeconds = 60;

        /// <summary>
        /// Where the script leaves its own process id for the program it runs. That program is
        /// started by a PowerShell sharing its console, which is exactly what a prompt looks
        /// like, and without this a window came back from one update and was lost at the next.
        /// </summary>
        internal const string ScriptIdVariable = "TOPSPEED_WINDOW_SCRIPT";

        /// <summary>
        /// Starts the script and says so. Returns false, having started nothing, when this
        /// process shares its console or the script could not be started; the caller then says
        /// to run the program again, as before.
        /// </summary>
        public static bool TryWaitAndAttachAgain(string directory)
        {
            if (!HasConsoleToItself())
                return false;

            var script = BuildAttachScript(
                directory,
                ProgramPath(directory),
                ControlEndpoint.PipeNameFor(directory),
                ClosePrompt());

            using var started = TryStart(script);
            if (started == null)
                return false;

            Say(LocalizationService.Mark("The server is updating. This window will attach to it again when it is back."));
            return true;
        }

        /// <summary>
        /// For a server somebody started themselves, in a window of its own: starts the script
        /// that will start it again in this window once it has gone and the update is done.
        /// Called before the updater is, because the updater is then told not to start the server
        /// itself, and the server must never be left with nobody to bring it back.
        ///
        /// Returns the script so the caller can end it if the updater cannot be started after
        /// all: it would otherwise sit waiting for this server to exit, and start a second copy of
        /// it whenever somebody next closed it. Null, having started nothing, when the window is
        /// shared or the script could not be started; the updater then brings the server back in
        /// a new window, as it always did.
        /// </summary>
        public static Process? TryStartWindowReturn(string directory, int serverProcessId)
        {
            if (!HasConsoleToItself())
                return null;

            return TryStart(BuildRestartScript(directory, ProgramPath(directory), serverProcessId, ClosePrompt()));
        }

        /// <summary>Said once the updater has been started and the window is spoken for.</summary>
        public static void AnnounceWindowReturn()
        {
            Say(LocalizationService.Mark("When the update is done, the server will start again in this window."));
        }

        /// <summary>
        /// The script an attached window is handed to. Built apart from being run so it can be
        /// read without a console to run it in.
        /// </summary>
        public static string BuildAttachScript(string directory, string program, string pipeName, string closePrompt)
        {
            var script = BeginScript(directory);
            script.Append("$pipe = ").Append(Quote(@"\\.\pipe\" + pipeName)).Append('\n');
            AppendWaitForUpdate(script);

            // Then the server, which takes a moment to start and to open its endpoint. Nothing
            // from the old server can be mistaken for it: a pipe goes with the process that made
            // it, and that process was gone before the updater began.
            script.Append("$j = 0\n");
            script.Append("while ($j -lt ")
                .Append((ServerWaitSeconds * 2).ToString(CultureInfo.InvariantCulture))
                .Append(") { try { if ([System.IO.Directory]::GetFiles('\\\\.\\pipe\\') -contains $pipe) { break } } catch { }; Start-Sleep -Milliseconds 500; $j++ }\n");

            AppendRun(script, program, " --attach", closePrompt);
            return script.ToString();
        }

        /// <summary>
        /// The script a server's own window is handed to. It starts the server with no arguments,
        /// as the updater and the Linux and macOS handoff both do, and whatever version is in the
        /// folder by then: one that failed to update comes back as it was rather than not at all.
        /// </summary>
        public static string BuildRestartScript(string directory, string program, int serverProcessId, string closePrompt)
        {
            var script = BeginScript(directory);

            // The server first. It starts this script before it has finished, and the marker is
            // only worth reading once it has gone. Bounded, so that a server which never left
            // cannot keep a window waiting forever.
            script.Append("$k = 0\n");
            script.Append("while ((Get-Process -Id ")
                .Append(serverProcessId.ToString(CultureInfo.InvariantCulture))
                .Append(" -ErrorAction SilentlyContinue) -and $k -lt ")
                .Append((UpdateWaitSeconds * 2).ToString(CultureInfo.InvariantCulture))
                .Append(") { Start-Sleep -Milliseconds 500; $k++ }\n");

            AppendWaitForUpdate(script);
            AppendRun(script, program, string.Empty, closePrompt);
            return script.ToString();
        }

        private static StringBuilder BeginScript(string directory)
        {
            var script = new StringBuilder();

            // Windows PowerShell draws a progress bar the first time it loads its modules, over
            // the top of the window and into whatever a screen reader is following.
            script.Append("$ProgressPreference = 'SilentlyContinue'\n");
            script.Append("$dir = ").Append(Quote(directory)).Append('\n');
            script.Append("$marker = Join-Path $dir ").Append(Quote(UpdateMarker.FileName)).Append('\n');
            return script;
        }

        /// <summary>
        /// The marker is cleared once the files are in place, or once the update has failed.
        /// Bounded, as every wait on this file is.
        /// </summary>
        private static void AppendWaitForUpdate(StringBuilder script)
        {
            script.Append("$i = 0\n");
            script.Append("while ((Test-Path -LiteralPath $marker) -and $i -lt ")
                .Append((UpdateWaitSeconds * 2).ToString(CultureInfo.InvariantCulture))
                .Append(") { Start-Sleep -Milliseconds 500; $i++ }\n");
        }

        private static void AppendRun(StringBuilder script, string program, string arguments, string closePrompt)
        {
            // Run from the folder, as the window it replaces was.
            script.Append("$env:").Append(ScriptIdVariable).Append(" = $PID\n");
            script.Append("Set-Location -LiteralPath $dir\n");
            script.Append("& ").Append(Quote(program)).Append(arguments).Append('\n');

            // A program that ended on an error says why and then closes with the script. Started
            // from a file manager, that is before anybody could hear it, so it waits to be told.
            script.Append("if ($LASTEXITCODE -ne 0) { [Console]::WriteLine(").Append(Quote(closePrompt))
                .Append("); [void][Console]::ReadLine() }\n");
        }

        private static string ProgramPath(string directory)
        {
            return Environment.ProcessPath
                ?? Path.Combine(directory, RuntimeAssetResolver.ResolveExecutableFileName(ServerUpdateConfig.Default.ServerEntryName));
        }

        private static string ClosePrompt()
        {
            return LocalizationService.Translate(LocalizationService.Mark("Press Enter to close this window."));
        }

        /// <summary>Starts a script in this console, or returns null having started nothing.</summary>
        private static Process? TryStart(string script)
        {
            var powerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(powerShell))
                return null;

            var startInfo = new ProcessStartInfo(powerShell)
            {
                UseShellExecute = false,

                // Out of the server folder, so the script holds nothing there while it waits.
                WorkingDirectory = Environment.SystemDirectory
            };
            startInfo.ArgumentList.Add("-NoLogo");
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");

            // Encoded so that no folder name, however it is spelled, has to survive being quoted
            // on a command line.
            startInfo.ArgumentList.Add("-EncodedCommand");
            startInfo.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));

            try
            {
                return Process.Start(startInfo);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is IOException || e is InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>A PowerShell string that means exactly the text given and expands nothing.</summary>
        private static string Quote(string text)
        {
            return "'" + text.Replace("'", "''") + "'";
        }

        /// <summary>
        /// Whether the program that started this one is sharing its console, which is what a
        /// prompt does: it waits on this process and takes the keyboard back the moment it ends.
        ///
        /// Asked about the parent rather than about whether anything else is attached at all.
        /// Screen readers attach to the console they are reading, so to the people most likely to
        /// be listening to this window it never looks like its own, and a window started from
        /// File Explorer was handed back to Explorer every time. A screen reader only reads; it
        /// is never what started the program.
        /// </summary>
        private static bool HasConsoleToItself()
        {
            var parent = ParentProcessId();
            if (parent == 0)
                return false;

            var processes = new uint[16];
            var count = GetConsoleProcessList(processes, (uint)processes.Length);
            if (count > processes.Length)
            {
                processes = new uint[count + 8];
                count = GetConsoleProcessList(processes, (uint)processes.Length);
            }

            if (count == 0 || count > processes.Length)
                return false;

            return !ParentWillTakeKeyboard(
                processes.AsSpan(0, (int)count),
                parent,
                Environment.GetEnvironmentVariable(ScriptIdVariable));
        }

        /// <summary>
        /// Whether the parent is in this console and will read from it once this process leaves.
        /// Our own script is in it and will not: it ends when the program it ran does. It is
        /// known by its id rather than by the variable being there at all, because everything
        /// started from this window inherits the variable, a prompt included.
        /// </summary>
        internal static bool ParentWillTakeKeyboard(ReadOnlySpan<uint> inConsole, uint parent, string? scriptId)
        {
            if (!inConsole.Contains(parent))
                return false;

            return !uint.TryParse(scriptId, NumberStyles.None, CultureInfo.InvariantCulture, out var script)
                || script != parent;
        }

        /// <summary>The id of the process that started this one, or 0 when it cannot be told.</summary>
        private static uint ParentProcessId()
        {
            var info = new ProcessBasicInformation();
            using var self = Process.GetCurrentProcess();
            var status = NtQueryInformationProcess(
                self.Handle,
                0,
                ref info,
                Marshal.SizeOf<ProcessBasicInformation>(),
                out _);

            return status == 0 ? (uint)info.InheritedFromUniqueProcessId.ToUInt64() : 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessBasicInformation
        {
            public IntPtr ExitStatus;
            public IntPtr PebBaseAddress;
            public UIntPtr AffinityMask;
            public IntPtr BasePriority;
            public UIntPtr UniqueProcessId;
            public UIntPtr InheritedFromUniqueProcessId;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(
            IntPtr processHandle,
            int processInformationClass,
            ref ProcessBasicInformation processInformation,
            int processInformationLength,
            out int returnLength);

        private static void Say(string text)
        {
            try
            {
                Console.WriteLine(LocalizationService.Translate(text));
            }
            catch (IOException)
            {
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetConsoleProcessList(uint[] processList, uint processCount);
    }
}
