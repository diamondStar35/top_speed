using System;
using System.Runtime.InteropServices;

namespace TopSpeed.Input.Devices.Keyboard
{
    // VoiceOver watches the arrow chords (Left+Right toggles QuickNav, Up+Left and Up+Right turn the
    // rotor) and keeps some of their key events. A lost key-up leaves the car accelerating or steering
    // by itself, and a lost key-down leaves it not steering while the key is held. The hardware state
    // has neither problem.
    //
    // Only the arrows, deliberately. Reading a key from here means seeing it even when VoiceOver has
    // already answered it, so any other key would make VoiceOver's commands act in the game as well.
    //
    // CGEventSourceKeyState reads shared state rather than listening to events: it needs no
    // accessibility permission, and is cheap enough to call every frame.
    internal sealed class MacArrowKeys : IHardwareKeys
    {
        private const string ApplicationServices =
            "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

        private const int HidSystemState = 1;

        private const ushort LeftArrow = 123;
        private const ushort RightArrow = 124;
        private const ushort DownArrow = 125;
        private const ushort UpArrow = 126;
        private const ushort CapsLock = 57;
        private const ushort LeftOption = 58;
        private const ushort LeftControl = 59;
        private const ushort RightOption = 61;
        private const ushort RightControl = 62;

        private MacArrowKeys()
        {
        }

        /// <summary>Null anywhere but macOS, or if the system cannot be asked.</summary>
        public static MacArrowKeys? TryCreate()
        {
            if (!OperatingSystem.IsMacOS())
                return null;

            try
            {
                IsHeld(UpArrow);
                return new MacArrowKeys();
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                return null;
            }
        }

        public bool ScreenReaderKeysHeld =>
            IsHeld(CapsLock) ||
            ((IsHeld(LeftControl) || IsHeld(RightControl)) && (IsHeld(LeftOption) || IsHeld(RightOption)));

        public bool TryRead(InputKey key, out bool down)
        {
            switch (key)
            {
                case InputKey.Up: down = IsHeld(UpArrow); return true;
                case InputKey.Down: down = IsHeld(DownArrow); return true;
                case InputKey.Left: down = IsHeld(LeftArrow); return true;
                case InputKey.Right: down = IsHeld(RightArrow); return true;
                default: down = false; return false;
            }
        }

        private static bool IsHeld(ushort keyCode) => CGEventSourceKeyState(HidSystemState, keyCode);

        [DllImport(ApplicationServices)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CGEventSourceKeyState(int stateId, ushort keyCode);
    }
}
