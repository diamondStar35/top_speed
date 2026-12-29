using System;
using System.IO;
using TopSpeed.Updater;
using Xunit;

namespace TopSpeed.Tests;

/// <summary>
/// What the updater does differently for a server running as a service: it must not start the
/// server itself, and it must remove the marker the Linux and macOS services wait on.
/// </summary>
[Trait("Category", "Behavior")]
public sealed class UpdaterServiceFlagsBehaviorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TopSpeed.Updater.Tests", Guid.NewGuid().ToString("N"));
    private readonly Options _options;

    public UpdaterServiceFlagsBehaviorTests()
    {
        Directory.CreateDirectory(_root);
        var zip = Path.Combine(_root, "update.zip");
        File.WriteAllBytes(zip, Array.Empty<byte>());
        _options = new Options
        {
            ProcessId = 1234,
            ZipPath = zip,
            TargetDir = _root,
            GameName = "TopSpeed.Server"
        };
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TheFlagsSurviveBeingPassedOn(bool noRestart, bool startService)
    {
        // On Windows the updater passes its arguments on twice, to a copy of itself and then to
        // the one that finishes the update. A flag lost on the way would start a second server.
        _options.NoRestart = noRestart;
        _options.StartService = startService;

        var parsed = Arguments.Parse(Arguments.Build(_options).ToArray());

        parsed.NoRestart.Should().Be(noRestart);
        parsed.StartService.Should().Be(startService);
    }

    [Fact]
    public void TheServiceStartFlagIsSpelledTheWayTheServerPassesIt()
    {
        // The server writes this spelling into the updater's command line, and the updater
        // refuses any argument it does not know, so a mismatch would fail every service update
        // at its last step and leave the service stopped.
        var args = Arguments.Build(_options);
        args.Add("--service-start");

        Arguments.Parse(args.ToArray()).StartService.Should().BeTrue();
    }

    [Fact]
    public void WithoutTheFlagsTheUpdaterRestartsAsBefore()
    {
        var parsed = Arguments.Parse(Arguments.Build(_options).ToArray());

        parsed.NoRestart.Should().BeFalse();
        parsed.StartService.Should().BeFalse();
    }

    [Fact]
    public void NoRestartClearsTheMarkerAndStartsNothing()
    {
        // There is no server program in the folder, so starting one would throw.
        var marker = Path.Combine(_root, Marker.FileName);
        File.WriteAllText(marker, "1234");
        _options.NoRestart = true;

        Processes.Restart(_options, new Log(_options));

        File.Exists(marker).Should().BeFalse();
    }

    [Fact]
    public void AMissingMarkerIsNotAnError()
    {
        _options.NoRestart = true;

        var restart = () => Processes.Restart(_options, new Log(_options));

        restart.Should().NotThrow();
    }

    public void Dispose()
    {
        var expectedParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "TopSpeed.Updater.Tests"));
        if (Path.GetDirectoryName(Path.GetFullPath(_root)) != expectedParent)
            throw new InvalidOperationException("Unexpected test directory.");
        Directory.Delete(_root, recursive: true);
    }
}
