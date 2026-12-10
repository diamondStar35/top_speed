using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TopSpeed.Updater.Archive
{
    internal static class Installer
    {
        public static void Install(Options options, Log log)
        {
            Staging.RemoveLeftovers(options.TargetDir, log);
            using (var payload = new Payload(options, log))
            {
                // Fully decompress and validate the package before changing any installed file.
                payload.Extract(options);
                log.Write("Archive validated.");
                foreach (var relative in Order(payload.Files, options.GameName))
                {
                    Replacement.Install(Paths.Within(payload.Root, relative), Paths.Within(options.TargetDir, relative), log);
                }
            }
            try { File.Delete(options.ZipPath); }
            catch (IOException error) { log.Write("Could not remove the installed update archive: " + error.Message); }
            catch (UnauthorizedAccessException error) { log.Write("Could not remove the installed update archive: " + error.Message); }
            RemoveLegacyUpdater(options.TargetDir, log);
            log.Write("Update installed.");
        }

        /// <summary>
        /// Content first, then the program, and last the assembly that holds the version number.
        /// Archives list their files in any order, and an update that is cut off is only offered
        /// again while the installed version still reads as the old one.
        /// </summary>
        internal static IEnumerable<string> Order(IEnumerable<string> files, string gameName)
        {
            return files.OrderBy(file =>
            {
                if (string.Equals(Path.GetFileName(file), gameName + ".dll", StringComparison.OrdinalIgnoreCase))
                    return 2;
                return Path.GetFileName(file) == file ? 1 : 0;
            });
        }

        private static void RemoveLegacyUpdater(string root, Log log)
        {
            var names = new[]
            {
                Platform.Executable(Platform.LegacyName), Platform.LegacyName + ".exe.config",
                Platform.LegacyName + ".dll", Platform.LegacyName + ".deps.json",
                Platform.LegacyName + ".runtimeconfig.json", Platform.LegacyName + ".pdb"
            };
            foreach (var name in names)
            {
                try { File.Delete(Path.Combine(root, name)); }
                catch (IOException error) { log.Write("Could not remove legacy updater: " + error.Message); }
                catch (UnauthorizedAccessException error) { log.Write("Could not remove legacy updater: " + error.Message); }
            }
        }
    }
}
