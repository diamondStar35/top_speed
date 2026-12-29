using System;
using System.Linq;
using FluentAssertions;
using TopSpeed.Server.Commands;
using TopSpeed.Server.Service;
using Xunit;

namespace TopSpeed.Tests.Server.Service
{
    /// <summary>
    /// The help names the words that can follow "service". They are filled into the sentence
    /// rather than written in it, so that translating it cannot change what has to be typed.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class ServiceWordsBehavior
    {
        [Fact]
        public void EveryActionHasAWordAndEveryWordIsUnderstood()
        {
            var actions = ServiceConsole.Verbs.Select(word =>
            {
                ServiceConsole.TryParseVerb(word, out var action).Should().BeTrue("\"{0}\" is offered in the help", word);
                return action;
            });

            actions.Should().BeEquivalentTo(Enum.GetValues<ServiceAction>());
        }

        [Fact]
        public void TheWordsAreFilledIntoTheDescription()
        {
            var command = new CommandDefinition("service", "Add one of these: {0}.", _ => { }, "install, stop");
            command.Describe().Should().Be("Add one of these: install, stop.");
        }

        [Fact]
        public void ADescriptionWithoutWordsIsShownAsItIs()
        {
            new CommandDefinition("help", "Show commands.", () => { }).Describe().Should().Be("Show commands.");
        }
    }
}
