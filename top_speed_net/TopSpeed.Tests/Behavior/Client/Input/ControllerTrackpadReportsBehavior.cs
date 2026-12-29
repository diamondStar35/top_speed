using TopSpeed.Input;
using TopSpeed.Input.Backends.Sdl;
using TS.Sdl.Events;
using TS.Sdl.Input;
using Xunit;

namespace TopSpeed.Tests;

[Trait("Category", "Behavior")]
public sealed class ControllerTrackpadReportsBehaviorTests
{
    [Theory]
    [InlineData(0, 0.55f, 0.15f, (int)DriveIntent.ReportFuel)]
    [InlineData(1, 0.45f, 0.85f, (int)DriveIntent.ReportSpeed)]
    [InlineData(0, 0.10f, 0.26f, (int)DriveIntent.ReportTireState)]
    [InlineData(1, 0.85f, 0.65f, (int)DriveIntent.CurrentLapNr)]
    public void Swipe_ReportsOnceOnRelease(int pad, float endX, float endY, int intent)
    {
        var reports = new TrackpadReports();
        reports.Read(ControllerTrackpadMode.Both);
        reports.HandleEvent(Touch(EventType.GamepadTouchpadDown, pad, 0.5f, 0.5f));
        reports.Read(ControllerTrackpadMode.Both).Should().BeNull();

        reports.HandleEvent(Touch(EventType.GamepadTouchpadUp, pad, endX, endY));
        reports.Read(ControllerTrackpadMode.Both).Should().Be((DriveIntent)intent);
        reports.Read(ControllerTrackpadMode.Both).Should().BeNull();
    }

    [Theory]
    [InlineData(0, GamepadButton.Touchpad)]
    [InlineData(1, GamepadButton.Misc2)]
    public void Click_ReportsSummaryOnceAndConsumesTheSwipe(int pad, GamepadButton button)
    {
        var reports = new TrackpadReports();
        reports.Read(ControllerTrackpadMode.Both);
        reports.HandleEvent(Button(ControllerEventKind.ButtonDown, button));
        reports.HandleEvent(Touch(EventType.GamepadTouchpadDown, pad, 0.5f, 0.5f));
        reports.Read(ControllerTrackpadMode.Both).Should().Be(DriveIntent.ReportSummary);

        reports.HandleEvent(Button(ControllerEventKind.ButtonDown, button));
        reports.Read(ControllerTrackpadMode.Both).Should().BeNull();
        reports.HandleEvent(Button(ControllerEventKind.ButtonUp, button));
        reports.HandleEvent(Touch(EventType.GamepadTouchpadUp, pad, 0.5f, 0.15f));
        reports.Read(ControllerTrackpadMode.Both).Should().BeNull();
    }

    [Fact]
    public void Selection_IgnoresTheOtherPadAndClearsAnUnfinishedGesture()
    {
        var reports = new TrackpadReports();
        reports.Read(ControllerTrackpadMode.Left);
        reports.HandleEvent(Touch(EventType.GamepadTouchpadDown, 1, 0.5f, 0.5f));
        reports.HandleEvent(Touch(EventType.GamepadTouchpadUp, 1, 0.5f, 0.15f));
        reports.HandleEvent(Button(ControllerEventKind.ButtonDown, GamepadButton.Misc2));
        reports.Read(ControllerTrackpadMode.Left).Should().BeNull();

        reports.HandleEvent(Touch(EventType.GamepadTouchpadDown, 0, 0.5f, 0.5f));
        reports.Read(ControllerTrackpadMode.Off);
        reports.Read(ControllerTrackpadMode.Left);
        reports.HandleEvent(Touch(EventType.GamepadTouchpadUp, 0, 0.5f, 0.15f));
        reports.Read(ControllerTrackpadMode.Left).Should().BeNull();
    }

    [Fact]
    public void LightTap_DoesNotRequestAReport()
    {
        var reports = new TrackpadReports();
        reports.Read(ControllerTrackpadMode.Both);
        reports.HandleEvent(Touch(EventType.GamepadTouchpadDown, 0, 0.5f, 0.5f));
        reports.HandleEvent(Touch(EventType.GamepadTouchpadUp, 0, 0.52f, 0.48f));
        reports.Read(ControllerTrackpadMode.Both).Should().BeNull();
    }

    [Fact]
    public void DriveFrame_CarriesSummaryAlongsideOrdinaryButtonInput()
    {
        var input = new DriveInput(new DriveSettings { DeviceMode = InputDeviceMode.Controller });
        var keyboard = new InputState();
        input.Run(new DriveInputFrame(keyboard, true, default, false, null), 0f);
        var controller = new TopSpeed.Input.Devices.Controller.State { B2 = true };

        input.Run(new DriveInputFrame(keyboard, true, controller, false, null, DriveIntent.ReportSummary), 0f);
        input.Intents.IsTriggered(DriveIntent.ReportSummary).Should().BeTrue();
        input.Intents.IsTriggered(DriveIntent.GearUp).Should().BeTrue();
        input.Intents.IsTriggered(DriveIntent.ReportFuel).Should().BeFalse();
    }

    private static ControllerEvent Touch(EventType type, int pad, float x, float y)
    {
        var raw = new Event
        {
            GamepadTouchpad = new GamepadTouchpadEvent { Type = type, Which = 7, Touchpad = pad, X = x, Y = y }
        };
        ControllerEvents.TryConvert(raw, out var value).Should().BeTrue();
        return value;
    }

    private static ControllerEvent Button(ControllerEventKind kind, GamepadButton button)
    {
        return new ControllerEvent(kind, ControllerEventSource.Gamepad, 7, 0, (int)button);
    }
}
