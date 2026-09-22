using FluentAssertions;
using TopSpeed.Server.Service;
using Xunit;

namespace TopSpeed.Tests.Server.Service
{
    /// <summary>
    /// The command line options that act on the service. They are worded like the console's
    /// service command, and still answer to the order they were first given.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class ServiceFlagBehavior
    {
        [Theory]
        [InlineData("--service-status")]
        [InlineData("--service-install")]
        [InlineData("--service-uninstall")]
        [InlineData("--service-start")]
        [InlineData("--service-stop")]
        [InlineData("--service-restart")]
        public void EachActionIsNamedServiceFirst(string flag)
        {
            // Matching "service start" typed in the console, which is the order people reach
            // for. The name the server gives out is the name it was given.
            ServiceCommands.TryParseFlag(flag, out var action).Should().BeTrue();
            ServiceCommands.FlagFor(action).Should().Be(flag);
        }

        [Theory]
        [InlineData("--install-service", "--service-install")]
        [InlineData("--uninstall-service", "--service-uninstall")]
        [InlineData("--start-service", "--service-start")]
        [InlineData("--stop-service", "--service-stop")]
        [InlineData("--restart-service", "--service-restart")]
        [InlineData("--status-service", "--service-status")]
        [InlineData("--SERVICE-START", "--service-start")]
        public void EitherOrderOfTheWordsMeansTheSameAction(string typed, string meant)
        {
            // Whichever order comes to mind is the one that gets typed.
            ServiceCommands.TryParseFlag(typed, out var action).Should().BeTrue();
            ServiceCommands.FlagFor(action).Should().Be(meant);
        }

        [Theory]
        [InlineData("--service")]
        [InlineData("--service-")]
        [InlineData("--service-begin")]
        [InlineData("service-start")]
        [InlineData("--attach")]
        public void AnythingElseIsNotAServiceAction(string argument)
        {
            // --service alone is how a service manager starts the server, not a request to act
            // on the service, so mistaking it for one would stop every service from running.
            ServiceCommands.TryParseFlag(argument, out _).Should().BeFalse();
        }
    }
}
