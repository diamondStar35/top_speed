using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TopSpeed.Updater.Archive
{
    /// <summary>
    /// The folder an update is unpacked into. Its manifest lists every file the updater is about
    /// to put there, so a folder left by an interrupted update can be removed later without
    /// touching anything else that has been placed in it.
    /// </summary>
    internal sealed class Staging : IDisposable
    {
        public const string DirectoryPrefix = ".topspeed-update-";
        public const string ManifestName = ".topspeed-manifest";
        private readonly FileStream _manifest;
        private readonly Log _log;
        public string Root { get; }

        public Staging(string target, IEnumerable<string> files, Log log)
        {
            _log = log;
            Root = Paths.Within(target, DirectoryPrefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            // Held open until the update ends, however it ends, so that another updater can tell
            // a folder in use from an abandoned one.
            _manifest = new FileStream(Path.Combine(Root, ManifestName), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                var writer = new StreamWriter(_manifest);
                foreach (var file in files)
                    writer.WriteLine(file);
                writer.Flush();
                _manifest.Flush(flushToDisk: true);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            _manifest.Dispose();
            Remove(Root, _log);
        }

        public static void RemoveLeftovers(string target, Log log)
        {
            try
            {
                foreach (var directory in Directory.GetDirectories(target, DirectoryPrefix + "*"))
                {
                    if (Guid.TryParseExact(Path.GetFileName(directory).Substring(DirectoryPrefix.Length), "N", out _))
                        Remove(directory, log);
                }
            }
            catch (IOException error) { log.Write("Could not look for staging directories: " + error.Message); }
            catch (UnauthorizedAccessException error) { log.Write("Could not look for staging directories: " + error.Message); }
        }

        private static void Remove(string root, Log log)
        {
            var manifest = Path.Combine(root, ManifestName);
            // Without a manifest there is no telling whose files these are.
            if (!File.Exists(manifest))
                return;
            try
            {
                if (!RemoveListedFiles(root, manifest, log))
                    return;
                // Last, so that whatever could not be removed is still listed for the next update.
                File.Delete(manifest);
                Directory.Delete(root);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException
                || error is InvalidDataException || error is ArgumentException || error is NotSupportedException)
            {
                // Removing a leftover must never be the reason an update fails.
                log.Write("Could not remove staging directory: " + error.Message);
            }
        }

        private static bool RemoveListedFiles(string root, string manifest, Log log)
        {
            using (var stream = new FileStream(manifest, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (var reader = new StreamReader(stream))
            {
                var files = new List<string>();
                while (reader.ReadLine() is string line)
                    files.Add(Paths.Within(root, line));

                var directories = new HashSet<string>();
                var removed = true;
                foreach (var file in files)
                {
                    for (var parent = Path.GetDirectoryName(file)!; parent.Length > root.Length; parent = Path.GetDirectoryName(parent)!)
                        directories.Add(parent);
                    try { File.Delete(file); }
                    catch (DirectoryNotFoundException) { }
                    catch (IOException error) { removed = false; log.Write("Could not remove staged file: " + error.Message); }
                    catch (UnauthorizedAccessException error) { removed = false; log.Write("Could not remove staged file: " + error.Message); }
                }

                // Deepest first, and only the empty ones: anything else belongs to someone.
                foreach (var directory in directories.OrderByDescending(path => path.Length))
                {
                    try { Directory.Delete(directory); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                return removed;
            }
        }
    }
}
