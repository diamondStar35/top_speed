using FluentAssertions;
using TopSpeed.Server.Updates;
using Xunit;

namespace TopSpeed.Tests.Server
{
    /// <summary>
    /// The script a console server on Linux or macOS becomes while it updates itself.
    ///
    /// It cannot be run here, and by the time it runs there is no server left to report what went
    /// wrong with it — the process has already been replaced. So what is checked is everything
    /// that would be silently wrong: a path that loses its second half at a space, an updater
    /// that starts a second server behind this one's back, a wait with no end to it, or a final
    /// launch that forks instead of taking over the process id, which is the whole point.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class UpdateHandoffBehavior
    {
        private static string Script(string root = "/home/me/ts server", string skip = "")
        {
            return UpdateHandoff.BuildScript(
                root,
                root + "/TopSpeedUpdater",
                root + "/update.zip",
                "TopSpeed.Server",
                skip,
                root + "/TopSpeed.Server");
        }

        [Fact]
        public void TheUpdaterIsToldToSkipNothingSoThatItReplacesItselfToo()
        {
            // The current updater replaces every file, its own included. Telling it to skip
            // itself would leave every folder running whichever updater first arrived there.
            Script().Should().NotContain("--skip");
        }

        [Fact]
        public void TheOldUpdaterIsStillToldToSkipItself()
        {
            // A folder from before the current updater still has the old one, which cannot
            // survive rewriting its own file. The archive brings the current one, which it unpacks.
            Script(skip: "Updater").Should().Contain("--skip \"Updater\"");
        }

        [Fact]
        public void ItEndsByBecomingTheServerRatherThanStartingOne()
        {
            // Without exec the new server is a child of the script, the script exits, the shell
            // takes the terminal back, and the server is left in the background unable to read
            // it. That is the entire bug this exists to fix.
            Script().Should().Contain("exec \"/home/me/ts server/TopSpeed.Server\"");
        }

        [Fact]
        public void TheUpdaterIsGivenAProcessIdThatHasAlreadyGone()
        {
            // It insists on one and waits for it to exit. Naming this process would name the
            // shell that is waiting for the updater, so the wait would never end; omitting it is
            // refused outright, which is how this was found. An id that has already been reaped
            // satisfies the argument and the wait is over before it starts.
            //
            // Teaching the updater that the argument is optional would not have been enough: a
            // folder that has not been updated since it arrived still has the old updater.
            var script = Script();

            script.Should().Contain("true & _finished=$!");
            script.Should().Contain("wait \"$_finished\"");
            script.Should().Contain("--pid \"$_finished\"");
        }

        [Fact]
        public void TheUpdaterIsToldNotToStartAnything()
        {
            // Coming back is the script's job. An updater that also started one would leave two
            // servers wanting the same port.
            Script().Should().Contain("--no-restart");
        }

        [Fact]
        public void ItWaitsForTheUpdateToFinishAndGivesUpEventually()
        {
            var script = Script();

            script.Should().Contain("while [ -e \".updating\" ]");
            // An updater that died holding the marker must not leave a folder that can never
            // start a server again.
            script.Should().Contain("-lt 300");
        }

        [Fact]
        public void EveryPathIsQuoted()
        {
            // A folder with a space in its name is ordinary, and this same mistake already cost
            // us once on a Mac, where the error said nothing about spaces.
            var script = Script();

            script.Should().Contain("cd \"/home/me/ts server\"");
            script.Should().Contain("\"/home/me/ts server/TopSpeedUpdater\"");
            script.Should().Contain("\"/home/me/ts server/update.zip\"");
        }

        [Fact]
        public void ItRunsFromTheFolderBeingUpdated()
        {
            // The wait watches for a marker by its bare name, so the working directory has to be
            // the folder it will appear in.
            Script().Should().StartWith("cd \"");
        }

        [Fact]
        public void CharactersTheShellWouldActOnAreEscaped()
        {
            // A folder name is not a command. Nobody sensible has a dollar sign in one, and the
            // one who does should get a working server rather than an expansion.
            var script = UpdateHandoff.BuildScript(
                "/home/me/$HOME `id`",
                "/home/me/$HOME `id`/Updater",
                "/home/me/$HOME `id`/update.zip",
                "TopSpeed.Server",
                "Updater",
                "/home/me/$HOME `id`/TopSpeed.Server");

            script.Should().NotContain("\"/home/me/$HOME");
            script.Should().Contain("\\$HOME");
            script.Should().Contain("\\`id\\`");
        }
    }
}
