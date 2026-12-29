using System;
using System.ComponentModel;
using FluentAssertions;
using TopSpeed.Server.Service;
using Xunit;

namespace TopSpeed.Tests.Server.Service
{
    /// <summary>
    /// Why a service action failed, which has two ways of being lost: every refusal from the
    /// service manager arrives as the same exception, and the copy of the program that asks for
    /// administrator rights prints to a window nobody can see.
    /// </summary>
    [Trait("Category", "Behavior")]
    public class WindowsServiceFailureBehavior
    {
        private const int NoSuchService = 1060;
        private const int ServiceDisabled = 1058;
        private const int StillBeingRemoved = 1072;

        private static ServiceActionResult Refused(int error)
        {
            return WindowsServiceManager.Failure(new InvalidOperationException("Cannot start.", new Win32Exception(error)));
        }

        [Fact]
        public void A_missing_service_is_the_only_thing_called_a_missing_service()
        {
            Refused(NoSuchService).Message.Should().Contain("No service is installed");

            var disabled = Refused(ServiceDisabled);
            disabled.Succeeded.Should().BeFalse();
            disabled.Message.Should().Be(new Win32Exception(ServiceDisabled).Message);
        }

        [Fact]
        public void The_reason_survives_being_carried_as_an_exit_code()
        {
            var result = Refused(StillBeingRemoved);

            WindowsServiceManager.ExplainExitCode(result.ExitCode).Should().Be(result.Message)
                .And.Contain("Close the Services window");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(-532462766)]
        public void A_code_that_gives_no_reason_is_not_made_into_one(int code)
        {
            WindowsServiceManager.ExplainExitCode(code).Should().BeNull();
        }

        [Fact]
        public void A_refusal_with_no_number_is_still_a_failure()
        {
            Refused(0).Succeeded.Should().BeFalse();
        }
    }
}
