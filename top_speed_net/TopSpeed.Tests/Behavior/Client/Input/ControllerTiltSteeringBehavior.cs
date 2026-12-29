using System;
using TopSpeed.Input;
using TopSpeed.Input.Devices.Controller;
using Xunit;

namespace TopSpeed.Tests;

[Trait("Category", "Behavior")]
public sealed class ControllerTiltSteeringBehaviorTests
{
    [Fact]
    public void Tilt_IsCenteredAndProportionalInBothDirections()
    {
        ReadRoll(0).Should().Be(0);
        ReadRoll(2).Should().Be(0);
        ReadRoll(24).Should().Be(50);
        ReadRoll(-24).Should().Be(-50);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Tilt_ReturnsToCenterAfterRollingThroughNinetyDegrees(int direction)
    {
        ReadRoll(89 * direction).Should().Be(100 * direction);
        ReadRoll(95 * direction).Should().Be(100 * direction);
        ReadRoll(24 * direction).Should().Be(50 * direction);
        TiltSteering.Read(0.2f, 8.5f, 4.9f).Should().Be(0);
    }

    [Fact]
    public void Tilt_InvalidSamplesRespondWithNeutral()
    {
        TiltSteering.Read(0f, 0f, 0f).Should().Be(0);
        TiltSteering.Read(0f, 0f, 9.80665f).Should().Be(0);
        TiltSteering.Read(float.NaN, 9.80665f, 0f).Should().Be(0);
        ReadRoll(24).Should().Be(50);
    }

    [Fact]
    public void DriveFrame_UsesTiltWithoutChangingPedalsAndAllowsStickOverride()
    {
        var input = new DriveInput(new DriveSettings { DeviceMode = InputDeviceMode.Both });
        var keyboard = new InputState();
        var controller = new State { X = 2, Rz = 70 };

        input.Run(new DriveInputFrame(keyboard, true, controller, false, -50), 0f);
        input.Intents.GetAxisPercent(DriveIntent.Steering).Should().Be(-50);
        input.Intents.GetAxisPercent(DriveIntent.Throttle).Should().Be(70);

        input.Run(new DriveInputFrame(keyboard, true, controller, false, 0), 0f);
        input.Intents.GetAxisPercent(DriveIntent.Steering).Should().Be(0);

        input.Run(new DriveInputFrame(keyboard, true, controller, false, null), 0f);
        input.Intents.GetAxisPercent(DriveIntent.Steering).Should().Be(2);

        controller.X = 25;
        input.Run(new DriveInputFrame(keyboard, true, controller, false, -50), 0f);
        input.Intents.GetAxisPercent(DriveIntent.Steering).Should().Be(25);

        controller.X = 0;
        input.SetMenuNavigationActive(true);
        input.Run(new DriveInputFrame(keyboard, true, controller, false, -50), 0f);
        input.Intents.GetAxisPercent(DriveIntent.Steering).Should().Be(0);

        input.SetMenuNavigationActive(false);
        input.Run(new DriveInputFrame(keyboard, false, default, false, null), 0f);
        input.Intents.GetAxisPercent(DriveIntent.Steering).Should().Be(0);
    }

    private static int ReadRoll(float degrees)
    {
        const float gravity = 9.80665f;
        var radians = degrees * MathF.PI / 180f;
        return TiltSteering.Read(-gravity * MathF.Sin(radians), gravity * MathF.Cos(radians), 0f);
    }
}
