using System;
using TS.Sdl.Input;

namespace TopSpeed.Input.Backends.Sdl
{
    internal sealed class TrackpadReports
    {
        private const float SwipeThreshold = 0.22f;

        private readonly Contact[] _contacts = new Contact[2];
        private ControllerTrackpadMode _mode;
        private DriveIntent? _pendingReport;

        public DriveIntent? Read(ControllerTrackpadMode mode)
        {
            if (_mode != mode)
            {
                _mode = mode;
                Array.Clear(_contacts);
                _pendingReport = null;
            }

            var report = _pendingReport;
            _pendingReport = null;
            return report;
        }

        public void HandleEvent(in ControllerEvent value)
        {
            if (value.Source != ControllerEventSource.Gamepad || _mode == ControllerTrackpadMode.Off)
                return;

            switch (value.Kind)
            {
                case ControllerEventKind.TouchpadDown:
                case ControllerEventKind.TouchpadUp:
                    if (value.Value == 0 && IsEnabled(value.Index))
                        HandleContact(in value);
                    break;
                case ControllerEventKind.ButtonDown:
                case ControllerEventKind.ButtonUp:
                    // SDL maps the Steam Controller's left click to Touchpad and right click to Misc2.
                    var pad = (GamepadButton)value.Index switch
                    {
                        GamepadButton.Touchpad => 0,
                        GamepadButton.Misc2 => 1,
                        _ => -1
                    };
                    if (IsEnabled(pad))
                        HandleClick(pad, value.Kind == ControllerEventKind.ButtonDown);
                    break;
            }
        }

        private bool IsEnabled(int pad) => pad switch
        {
            0 => _mode is ControllerTrackpadMode.Left or ControllerTrackpadMode.Both,
            1 => _mode is ControllerTrackpadMode.Right or ControllerTrackpadMode.Both,
            _ => false
        };

        private void HandleClick(int pad, bool down)
        {
            ref var contact = ref _contacts[pad];
            if (down && !contact.ClickHeld)
            {
                contact.Clicked = true;
                _pendingReport = DriveIntent.ReportSummary;
            }
            contact.ClickHeld = down;
        }

        private void HandleContact(in ControllerEvent value)
        {
            ref var contact = ref _contacts[value.Index];
            if (value.Kind == ControllerEventKind.TouchpadDown)
            {
                contact.Active = true;
                contact.Clicked = contact.ClickHeld;
                contact.StartX = value.X;
                contact.StartY = value.Y;
                return;
            }

            var shouldReport = contact.Active && !contact.Clicked && _pendingReport != DriveIntent.ReportSummary;
            contact.Active = false;
            if (!shouldReport)
                return;

            var dx = value.X - contact.StartX;
            var dy = value.Y - contact.StartY;
            if (!float.IsFinite(dx) || !float.IsFinite(dy) || MathF.Max(MathF.Abs(dx), MathF.Abs(dy)) < SwipeThreshold)
                return;

            _pendingReport = MathF.Abs(dx) > MathF.Abs(dy)
                ? (dx < 0f ? DriveIntent.ReportTireState : DriveIntent.CurrentLapNr)
                : (dy < 0f ? DriveIntent.ReportFuel : DriveIntent.ReportSpeed);
        }

        private struct Contact
        {
            public bool Active;
            public bool Clicked;
            public bool ClickHeld;
            public float StartX;
            public float StartY;
        }
    }
}
