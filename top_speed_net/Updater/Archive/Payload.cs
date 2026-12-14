using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace TopSpeed.Updater.Archive
{
    internal sealed class Payload : IDisposable
    {
        private readonly string _target;
        private readonly Log _log;
        private readonly List<string> _files = new List<string>();
        private Staging? _staging;
        public string Root => _staging?.Root ?? throw new InvalidOperationException("The update has not been extracted.");
        public IReadOnlyList<string> Files => _files;

        public Payload(Options options, Log log)
        {
            _target = Path.GetFullPath(options.TargetDir);
            _log = log;
        }

        public void Extract(Options options)
        {
            using (var archive = ZipFile.OpenRead(options.ZipPath))
            {
                var entries = SelectEntries(options, archive);
                _staging = new Staging(_target, _files, _log);
                for (var i = 0; i < entries.Count; i++)
                {
                    var staged = Paths.Within(Root, _files[i]);
                    Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                    entries[i].ExtractToFile(staged, overwrite: false);
                }
            }
            RequireExecutable(options.GameName);
            RequireExecutable(Platform.UpdaterName);
        }

        private List<ZipArchiveEntry> SelectEntries(Options options, ZipArchive archive)
        {
            var entries = new List<ZipArchiveEntry>();
            var prefix = Paths.BundlePrefix(options, archive);
            foreach (var entry in archive.Entries)
            {
                var relative = Paths.Relative(entry.FullName, prefix);
                if (relative.Length == 0)
                    continue;
                // Validate directory entries too, before deciding whether to extract them.
                Paths.Within(_target, relative);
                if (entry.FullName.EndsWith("/", StringComparison.Ordinal)
                    || entry.FullName.EndsWith("\\", StringComparison.Ordinal)
                    || Paths.Skip(options.SkipName, relative))
                    continue;
                entries.Add(entry);
                _files.Add(relative);
            }
            return entries;
        }

        private void RequireExecutable(string stem)
        {
            var path = Path.Combine(Root, Platform.Executable(stem));
            if (!File.Exists(path))
                throw new InvalidDataException("The update archive is missing " + Platform.Executable(stem));
            using (var file = File.OpenRead(path))
            {
                if (file.Length == 0 || (Platform.IsWindows && (file.ReadByte() != 'M' || file.ReadByte() != 'Z')))
                    throw new InvalidDataException("The update archive contains an invalid executable: " + stem);
            }
        }

        public void Dispose() => _staging?.Dispose();
    }
}
