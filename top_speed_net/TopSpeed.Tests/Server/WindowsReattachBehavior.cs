using System;
using FluentAssertions;
using TopSpeed.Server.Control;
using TopSpeed.Server.Updates;
using Xunit;

namespace TopSpeed.Tests.Server
{
    /// <summary>
    /// The script an attached Windows window is handed to when its server leaves to update. It is
    /// not run here, so what is checked is what would be silently wrong: that it waits for the
    /// update before touching the folder, and not forever; that it waits for the new server's own
    /// pipe; that it ends by running the updated program, attached; and that no folder name can
    /// break out of its quotes.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class WindowsReattachBehavior
    {
        private const string Folder = @"C:\games\Bob's server";
        private const string Program = @"C:\games\Bob's server\TopSpeed.Server.exe";

        private static string Script() => WindowsReattach.BuildAttachScript(Folder, Program, "topspeed-abc", "Press Enter.");

        [Fact]
        public void ItQuotesTheFolderSoThatNothingInItsNameIsRead()
        {
            Script().Should().Contain("\n$dir = 'C:\\games\\Bob''s server'\n");
        }

        [Fact]
        public void ItDrawsNoProgressBarOverTheWindow()
        {
            Script().Should().StartWith("$ProgressPreference = 'SilentlyContinue'\n");
        }

        [Fact]
        public void ItWaitsForTheUpdateToFinishAndGivesUpEventually()
        {
            var script = Script();
            script.Should().Contain("$marker = Join-Path $dir '" + UpdateMarker.FileName + "'");
            script.Should().Contain("while ((Test-Path -LiteralPath $marker) -and $i -lt "
                + (int)UpdateMarker.AssumeAbandonedAfter.TotalSeconds * 2 + ")");
        }

        [Fact]
        public void ItWaitsForThisFoldersPipeOnceTheUpdateIsOver()
        {
            var script = Script();
            script.Should().Contain(@"$pipe = '\\.\pipe\topspeed-abc'");

            var marker = script.IndexOf("Test-Path -LiteralPath $marker", StringComparison.Ordinal);
            var pipe = script.IndexOf("-contains $pipe", StringComparison.Ordinal);
            var attach = script.IndexOf("--attach", StringComparison.Ordinal);

            marker.Should().BePositive();
            pipe.Should().BeGreaterThan(marker, "the pipe is waited for once the update is over");
            attach.Should().BeGreaterThan(pipe, "and the program is only run once the server is back");
        }

        [Fact]
        public void ItRunsTheUpdatedProgramAttachedFromTheServerFolder()
        {
            var script = Script();
            script.Should().Contain("Set-Location -LiteralPath $dir\n& 'C:\\games\\Bob''s server\\TopSpeed.Server.exe' --attach\n");
        }

        [Fact]
        public void BothScriptsSayWhichProcessTheyAreBeforeRunningTheProgram()
        {
            var restart = WindowsReattach.BuildRestartScript(Folder, Program, 4242, "Press Enter.");
            foreach (var script in new[] { Script(), restart })
            {
                var id = script.IndexOf("$env:" + WindowsReattach.ScriptIdVariable + " = $PID\n", StringComparison.Ordinal);
                id.Should().BePositive();
                script.IndexOf("& '", StringComparison.Ordinal).Should().BeGreaterThan(id);
            }
        }

        [Theory]
        [InlineData(null, true)]
        [InlineData("", true)]
        [InlineData("300", true)]
        [InlineData("200", false)]
        public void OnlyOurOwnScriptMaySitInTheConsoleAsTheParent(string? scriptId, bool takesKeyboard)
        {
            WindowsReattach.ParentWillTakeKeyboard(new uint[] { 100, 200 }, 200, scriptId).Should().Be(takesKeyboard);
        }

        [Fact]
        public void AParentOutsideTheConsoleNeverTakesTheKeyboard()
        {
            // 300 is a screen reader or the like: attached, but not what started the program.
            WindowsReattach.ParentWillTakeKeyboard(new uint[] { 100, 300 }, 200, null).Should().BeFalse();
        }

        [Fact]
        public void AWindowThatCouldNotAttachWaitsToBeClosed()
        {
            Script().Should().EndWith(
                "if ($LASTEXITCODE -ne 0) { [Console]::WriteLine('Press Enter.'); [void][Console]::ReadLine() }\n");
        }
    }
}
