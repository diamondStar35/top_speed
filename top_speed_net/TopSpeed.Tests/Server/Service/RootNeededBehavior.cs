using System.IO;
using FluentAssertions;
using TopSpeed.Server.Service;
using Xunit;

namespace TopSpeed.Tests.Server.Service
{
    /// <summary>
    /// The one thing the server says on Linux and macOS when it is asked to touch the service
    /// without root. It replaced a route that wrote scripts, so it is now the whole of what
    /// somebody gets: if it names the wrong command they have nothing else to go on.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class RootNeededBehavior
    {
        private static readonly string Folder = Path.Combine(Path.GetTempPath(), "ts root needed");

        [Fact]
        public void ItNamesTheCommandForTheActionThatWasAskedFor()
        {
            // One message serves five actions, so the flag is the only part that distinguishes
            // them. Getting it wrong would tell somebody asking to stop the service to install it.
            ServiceCommands.RootNeeded(Folder, ServiceAction.Install).Should().Contain("--service-install");
            ServiceCommands.RootNeeded(Folder, ServiceAction.Uninstall).Should().Contain("--service-uninstall");
            ServiceCommands.RootNeeded(Folder, ServiceAction.Start).Should().Contain("--service-start");
            ServiceCommands.RootNeeded(Folder, ServiceAction.Stop).Should().Contain("--service-stop");
            ServiceCommands.RootNeeded(Folder, ServiceAction.Restart).Should().Contain("--service-restart");
        }

        [Fact]
        public void TheCommandIsAbsoluteAndQuotedSoItCanBePastedFromAnywhere()
        {
            var message = ServiceCommands.RootNeeded(Folder, ServiceAction.Install);

            // Relative would only work from the server's own folder, which is not where somebody
            // reading this necessarily is. Quoted because a folder name with a space in it is
            // ordinary and produced a command that failed while looking correct.
            message.Should().Contain("sudo \"" + ServiceIdentity.ExecutablePathFor(Folder) + "\"");
        }

        [Theory]
        [InlineData("install", "--service-install")]
        [InlineData("uninstall", "--service-uninstall")]
        [InlineData("start", "--service-start")]
        [InlineData("stop", "--service-stop")]
        [InlineData("restart", "--service-restart")]
        public void TheAnswerNamesTheVerbThatWasTyped(string verb, string flag)
        {
            // The service command took this route before the verb had been read, so every one of
            // them was answered with the install command. It reads as correct unless the verb is
            // compared against the flag, which is exactly why it needs checking here.
            ServiceConsole.UnprivilegedAnswer(verb, Folder).Should().Contain(flag);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("frobnicate")]
        public void NoVerbOrAnUnknownOneFallsBackToInstalling(string verb)
        {
            // Where the menu would have opened. Install is what somebody opening it almost always
            // wants, and an unknown word is treated as none, as it is everywhere else.
            ServiceConsole.UnprivilegedAnswer(verb, Folder).Should().Contain("--service-install");
        }

        [Fact]
        public void AskingForTheServiceSaysNothingAboutRunningTheServerAsRoot()
        {
            // Two different mistakes made at two different moments. This one is read every time
            // a service command is typed without sudo, so advice about something the person is
            // not doing is noise on the second reading and every one after.
            var message = ServiceCommands.RootNeeded(Folder, ServiceAction.Install);

            message.Should().NotContain("shouldn't");
            message.Should().NotContain("updates");
        }

        [Fact]
        public void RunningTheServerAsRootSaysWhatItWouldCostAndNamesNoCommand()
        {
            // Somebody here was trying to start a server, not install a service, so naming the
            // install command would be a guess at what they meant that is wrong as often as it
            // is right. What they need is why they were stopped.
            var message = ServiceCommands.DoNotRunAsRoot();

            message.Should().Contain("cannot replace");
            message.Should().NotContain("--service-install");
            message.Should().NotContain("sudo \"");
        }
    }
}
