using System.IO;
using TopSpeed.Updater.Mac;
using Xunit;

namespace TopSpeed.Tests;

public sealed class UpdaterRestartBehaviorTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "games"));

    [Fact]
    public void MacBundle_IsFoundFromTheExecutableInside()
    {
        var bundle = Path.Combine(Root, "Top Speed.app");

        Bundle.Find(Path.Combine(bundle, "Contents", "MacOS", "TopSpeed")).Should().Be(bundle);
    }

    [Theory]
    [InlineData("TopSpeed.Server")]
    [InlineData("TopSpeed/Contents/MacOS/TopSpeed")]
    [InlineData("TopSpeed.app/TopSpeed")]
    [InlineData("TopSpeed.app/Contents/Resources/TopSpeed")]
    public void MacBundle_IsNotFoundForAProgramOutsideOne(string executable)
    {
        Bundle.Find(Path.Combine(Root, executable)).Should().BeNull();
    }
}
