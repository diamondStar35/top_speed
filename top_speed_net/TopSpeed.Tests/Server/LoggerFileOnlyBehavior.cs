using System;
using System.IO;
using FluentAssertions;
using TopSpeed.Server.Logging;
using Xunit;

namespace TopSpeed.Tests.Server
{
    /// <summary>
    /// A message the caller has already shown on the console in its own words is put in the log
    /// file only. What matters is that the file still gets it, with its level, and that the
    /// levels still decide whether it is kept at all.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class LoggerFileOnlyBehavior : IDisposable
    {
        private readonly string _folder;

        public LoggerFileOnlyBehavior()
        {
            _folder = Path.Combine(Path.GetTempPath(), "ts-filelog-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        [Fact]
        public void TheFileStillGetsTheMessageWithItsLevel()
        {
            var path = Path.Combine(_folder, "server.log");
            using (var logger = new Logger(LogLevel.Info, path, writeToConsole: false))
                logger.LogToFileOnly(LogLevel.Info, "Installing server update 1.2.3.");

            File.ReadAllText(path).Should().Contain("[info] Installing server update 1.2.3.");
        }

        [Fact]
        public void ALevelThatIsSwitchedOffIsNotKept()
        {
            var path = Path.Combine(_folder, "server.log");
            using (var logger = new Logger(LogLevel.Error | LogLevel.Warning, path, writeToConsole: false))
                logger.LogToFileOnly(LogLevel.Info, "Installing server update 1.2.3.");

            File.ReadAllText(path).Should().BeEmpty();
        }
    }
}
