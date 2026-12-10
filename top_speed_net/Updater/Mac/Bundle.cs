using System;
using System.Diagnostics;
using System.IO;

namespace TopSpeed.Updater.Mac
{
    internal static class Bundle
    {
        private const int OpenTimeoutMilliseconds = 30_000;

        /// <summary>The app bundle the executable belongs to, or null if it is not in one.</summary>
        public static string? Find(string executable)
        {
            var programs = Path.GetDirectoryName(executable);
            var contents = Path.GetDirectoryName(programs);
            var bundle = Path.GetDirectoryName(contents);
            return Path.GetFileName(programs) == "MacOS"
                && Path.GetFileName(contents) == "Contents"
                && string.Equals(Path.GetExtension(bundle), ".app", StringComparison.OrdinalIgnoreCase)
                    ? bundle
                    : null;
        }

        /// <summary>
        /// Opens the app the way Finder does. An app whose executable is run directly from the
        /// background starts behind whatever is in front, without keyboard focus.
        /// </summary>
        public static bool TryOpen(string executable, Log log)
        {
            var bundle = Find(executable);
            if (bundle == null)
                return false;
            try
            {
                using (var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "/usr/bin/open",
                    // A new instance, so an app that has only just closed is not mistaken for a running one.
                    Arguments = "-n " + Processes.Quote(bundle),
                    UseShellExecute = false
                }))
                {
                    if (process == null)
                        return false;
                    // If it is still going it may yet start the app, so do not start a second one.
                    if (!process.WaitForExit(OpenTimeoutMilliseconds) || process.ExitCode == 0)
                        return true;
                    log.Write("The app could not be opened; open returned " + process.ExitCode + ".");
                }
            }
            catch (Exception error)
            {
                log.Write("The app could not be opened: " + error.Message);
            }
            return false;
        }
    }
}
