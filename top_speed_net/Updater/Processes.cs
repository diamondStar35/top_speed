using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace TopSpeed.Updater
{
    internal static class Processes
    {
        public static void Wait(int processId)
        {
            try
            {
                using (var process = Process.GetProcessById(processId))
                {
                    if (!process.WaitForExit(300_000))
                        throw new TimeoutException("The process did not exit within five minutes.");
                }
                Thread.Sleep(250);
            }
            catch (ArgumentException)
            {
                // The parent has already exited.
            }
        }

        public static void StartUpdater(string executable, string directory, Options options)
        {
            var start = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = directory,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var args = Arguments.Build(options);
#if NET472
            start.Arguments = string.Join(" ", args.Select(Quote));
#else
            foreach (var argument in args)
                start.ArgumentList.Add(argument);
#endif
            using (var process = Process.Start(start))
            {
                if (process == null)
                    throw new InvalidOperationException("The updater process could not be started.");
            }
        }

        /// <summary>
        /// The Linux updater is a single file that reads its assemblies out of itself as they are
        /// needed, so it cannot load any more once it has been replaced. Starting something harmless
        /// the way the game is started loads everything that takes while it still can.
        /// </summary>
        public static void PrepareToStartGame(Log log)
        {
            try
            {
                using (var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "/bin/sh",
                    Arguments = "-c :",
                    UseShellExecute = true
                }))
                {
                    process?.WaitForExit(5_000);
                }
            }
            catch (Exception error)
            {
                log.Write("Could not prepare to restart the application: " + error.Message);
            }
        }

        public static void StartGame(Options options, Log log)
        {
            var executable = Platform.ResolveExecutable(options.TargetDir, options.GameName);
            if (!File.Exists(executable))
                throw new FileNotFoundException("The updated executable was not found.", executable);
            if (Platform.IsMac && Mac.Bundle.TryOpen(executable, log))
            {
                log.Write("Application restarted.");
                return;
            }
            using (var process = Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = Path.GetDirectoryName(executable),
                UseShellExecute = true
            }))
            {
                if (process == null)
                    throw new InvalidOperationException("The updated application could not be started.");
                log.Write("Application restarted.");
            }
        }

        internal static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            var slashes = 0;
            foreach (var character in value)
            {
                if (character == '\\')
                {
                    slashes++;
                    continue;
                }
                result.Append('\\', character == '"' ? slashes * 2 + 1 : slashes);
                result.Append(character);
                slashes = 0;
            }
            result.Append('\\', slashes * 2);
            return result.Append('"').ToString();
        }
    }
}
