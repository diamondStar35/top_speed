using FluentAssertions;
using TopSpeed.Server.CommandLine;
using Xunit;

namespace TopSpeed.Tests.Server
{
    /// <summary>
    /// The server refuses a command line it does not understand rather than starting anyway.
    /// It used to ignore unknown options, so a mistyped service option started an ordinary
    /// server instead, and typed with sudo, started one as root.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class CommandLineCheckBehavior
    {
        [Theory]
        [InlineData()]
        [InlineData("--service")]
        [InlineData("--attach")]
        [InlineData("--help")]
        [InlineData("-h")]
        [InlineData("--service-install")]
        [InlineData("--install-service")]
        [InlineData("--SERVICE-START")]
        [InlineData("--port", "28630")]
        [InlineData("--port=28630")]
        [InlineData("--max-players", "8", "--motd", "Welcome to the track")]
        [InlineData("--log-level", "all", "--log-file", "server.log")]
        [InlineData("--log", "error,warning")]
        [InlineData("--motd", "--looks-like-an-option")]
        public void EverythingTheServerReadsIsAccepted(params string[] args)
        {
            // Including what the service managers, the updater and the window helper pass, which
            // is --service, --service-start and --attach. A refusal there would stop a service.
            CommandLineCheck.FindInvalid(args).Should().BeNull();
        }

        [Theory]
        [InlineData("--start-servce")]
        [InlineData("-port", "28630")]
        [InlineData("--verbose")]
        [InlineData("/?")]
        public void AnythingElseIsNamedAsTheProblem(params string[] args)
        {
            CommandLineCheck.FindInvalid(args).Should().Be(args[0]);
        }

        [Theory]
        [InlineData("--service", "install")]
        [InlineData("service", "install")]
        public void TheConsoleCommandTypedOnTheCommandLineIsRefused(string first, string second)
        {
            // The likeliest slip of all. --service on its own is valid, so the word after it is
            // the one named.
            var invalid = CommandLineCheck.FindInvalid(new[] { first, second });

            invalid.Should().NotBeNull();
        }

        [Theory]
        [InlineData("--port")]
        [InlineData("--port=")]
        [InlineData("--log-file")]
        public void AnOptionMissingItsValueIsRefused(string typed)
        {
            // It used to be ignored, leaving the setting as it was while looking as if it had
            // been changed.
            CommandLineCheck.FindInvalid(new[] { typed }).Should().Be(typed);
        }

        [Fact]
        public void AStrayWordIsRefused()
        {
            CommandLineCheck.FindInvalid(new[] { "--port", "28630", "28631" }).Should().Be("28631");
        }
    }
}
