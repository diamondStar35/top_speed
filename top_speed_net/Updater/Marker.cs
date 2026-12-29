using System;
using System.IO;

namespace TopSpeed.Updater
{
    /// <summary>
    /// The file a server leaves in its folder while it is being updated. The Linux and macOS
    /// services wait for it to go before starting the server again, so it is removed whether
    /// the update worked or not.
    /// </summary>
    internal static class Marker
    {
        public const string FileName = ".updating";

        public static void Clear(string targetDir, Log log)
        {
            try
            {
                var path = Path.Combine(targetDir, FileName);
                if (!File.Exists(path))
                    return;
                File.Delete(path);
                log.Write("Cleared the update marker.");
            }
            catch (IOException error) { log.Write("Could not clear the update marker: " + error.Message); }
            catch (UnauthorizedAccessException error) { log.Write("Could not clear the update marker: " + error.Message); }
        }
    }
}
