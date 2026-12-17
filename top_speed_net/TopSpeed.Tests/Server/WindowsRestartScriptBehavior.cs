using System;
using FluentAssertions;
using TopSpeed.Server.Control;
using TopSpeed.Server.Updates;
using Xunit;

namespace TopSpeed.Tests.Server
{
    /// <summary>
    /// The script a Windows server's own window is handed to when the server leaves to update. It
    /// is not run here, so what is checked is what would be silently wrong: that it waits for the
    /// old server to be gone before anything else, and then for the update, and neither forever;
    /// that it starts the server as the updater would, with no arguments, from the server folder;
    /// and that a server which then ends on an error leaves the window open to be heard.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class WindowsRestartScriptBehavior
    {
        private const string Folder = @"C:\games\Bob's server";
        private const string Program = @"C:\games\Bob's server\TopSpeed.Server.exe";

        private static string Script() => WindowsReattach.BuildRestartScript(Folder, Program, 4242, "Press Enter.");

        private static int Bound => (int)UpdateMarker.AssumeAbandonedAfter.TotalSeconds * 2;

        [Fact]
        public void ItWaitsForTheOldServerThenTheUpdateThenStartsTheServer()
        {
            var script = Script();
            var server = script.IndexOf("Get-Process -Id 4242 -ErrorAction SilentlyContinue", StringComparison.Ordinal);
            var marker = script.IndexOf("Test-Path -LiteralPath $marker", StringComparison.Ordinal);
            var start = script.IndexOf("& 'C:\\games\\Bob''s server\\TopSpeed.Server.exe'", StringComparison.Ordinal);

            server.Should().BePositive();
            marker.Should().BeGreaterThan(server, "the marker is only worth reading once the old server has gone");
            start.Should().BeGreaterThan(marker, "and the server only starts once the update is over");
        }

        [Fact]
        public void NeitherWaitGoesOnForever()
        {
            var script = Script();
            script.Should().Contain("-ErrorAction SilentlyContinue) -and $k -lt " + Bound + ")");
            script.Should().Contain("(Test-Path -LiteralPath $marker) -and $i -lt " + Bound + ")");
        }

        [Fact]
        public void ItStartsTheServerWithNoArgumentsFromTheServerFolder()
        {
            Script().Should().Contain("Set-Location -LiteralPath $dir\n& 'C:\\games\\Bob''s server\\TopSpeed.Server.exe'\n");
        }

        [Fact]
        public void AServerThatEndsOnAnErrorLeavesTheWindowOpenToBeHeard()
        {
            Script().Should().EndWith(
                "if ($LASTEXITCODE -ne 0) { [Console]::WriteLine('Press Enter.'); [void][Console]::ReadLine() }\n");
        }

        [Fact]
        public void ItDrawsNoProgressBarAndQuotesTheFolder()
        {
            var script = Script();
            script.Should().StartWith("$ProgressPreference = 'SilentlyContinue'\n$dir = 'C:\\games\\Bob''s server'\n");
        }
    }
}
