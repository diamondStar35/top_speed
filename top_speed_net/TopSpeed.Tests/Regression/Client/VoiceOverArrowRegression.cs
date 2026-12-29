using System;
using TopSpeed.Input;
using TopSpeed.Input.Devices.Keyboard.Backends.Eto;
using Xunit;

namespace TopSpeed.Tests;

[Trait("Category", "Regression")]
public sealed class VoiceOverArrowRegressionTests : IDisposable
{
    private readonly InputHarness.FakeKeyboardEventSource _events = new();
    private readonly InputHarness.FakeHardwareArrows _hardware = new();
    private readonly Device _device;

    public VoiceOverArrowRegressionTests()
    {
        _device = new Device(_events, _hardware);
    }

    [Fact]
    public void ArrowWithALostKeyUp_ShouldBeLetGoOf()
    {
        Press(InputKey.Up);
        IsDown(InputKey.Up).Should().BeTrue();

        _hardware.Release(InputKey.Up);

        IsDown(InputKey.Up).Should().BeFalse();
        _device.IsAnyKeyHeld(ignoreModifiers: false).Should().BeFalse();
    }

    [Fact]
    public void ArrowWithALostKeyDown_ShouldStillBeHeld()
    {
        Press(InputKey.Up);
        _hardware.Hold(InputKey.Left);

        IsDown(InputKey.Left).Should().BeTrue();
        IsDown(InputKey.Up).Should().BeTrue();
    }

    [Fact]
    public void OtherKeys_ShouldBeLeftToTheEvents()
    {
        _events.RaiseKeyDown(InputKey.RightShift);
        _hardware.Hold(InputKey.F7);

        IsDown(InputKey.RightShift).Should().BeTrue();
        IsDown(InputKey.F7).Should().BeFalse();
    }

    [Fact]
    public void ArrowInAScreenReaderCommand_ShouldStayUpUntilPressedAgain()
    {
        _hardware.ScreenReaderKeysHeld = true;
        _hardware.Hold(InputKey.Right);
        IsDown(InputKey.Right).Should().BeFalse();

        _hardware.ScreenReaderKeysHeld = false;
        IsDown(InputKey.Right).Should().BeFalse();

        _hardware.Release(InputKey.Right);
        IsDown(InputKey.Right).Should().BeFalse();
        _hardware.Hold(InputKey.Right);
        IsDown(InputKey.Right).Should().BeTrue();
    }

    [Fact]
    public void ArrowAlreadyHeld_ShouldSurviveAScreenReaderCommand()
    {
        _hardware.Hold(InputKey.Left);
        IsDown(InputKey.Left).Should().BeTrue();

        _hardware.ScreenReaderKeysHeld = true;

        IsDown(InputKey.Left).Should().BeTrue();
    }

    [Fact]
    public void ArrowPressedInAnotherWindow_ShouldNotCountOnTheWayBack()
    {
        _events.HasKeyboardFocus = false;
        _hardware.Hold(InputKey.Up);
        IsDown(InputKey.Up).Should().BeFalse();

        _events.HasKeyboardFocus = true;
        IsDown(InputKey.Up).Should().BeFalse();

        _hardware.Release(InputKey.Up);
        IsDown(InputKey.Up).Should().BeFalse();
        Press(InputKey.Up);
        IsDown(InputKey.Up).Should().BeTrue();
    }

    [Fact]
    public void ArrowHeldThroughAReset_ShouldNeedANewPress()
    {
        Press(InputKey.Up);
        IsDown(InputKey.Up).Should().BeTrue();

        _device.ResetHeldState();
        IsDown(InputKey.Up).Should().BeFalse();

        _events.RaiseKeyDown(InputKey.Up);
        IsDown(InputKey.Up).Should().BeTrue();
    }

    [Fact]
    public void ArrowHeldWhileSuspended_ShouldNotCountAfterwards()
    {
        _device.Suspend();
        _hardware.Hold(InputKey.Down);
        IsDown(InputKey.Down).Should().BeFalse();

        _device.Resume();

        IsDown(InputKey.Down).Should().BeFalse();
    }

    public void Dispose() => _device.Dispose();

    private void Press(InputKey key)
    {
        _hardware.Hold(key);
        _events.RaiseKeyDown(key);
    }

    // Asked both ways, because menus and driving read the keyboard differently.
    private bool IsDown(InputKey key)
    {
        var state = new InputState();
        _device.TryPopulateState(state).Should().BeTrue();
        var down = _device.IsDown(key);
        state.IsDown(key).Should().Be(down);
        return down;
    }
}
