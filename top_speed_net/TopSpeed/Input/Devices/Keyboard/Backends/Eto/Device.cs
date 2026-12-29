using System;
using TopSpeed.Runtime;

namespace TopSpeed.Input.Devices.Keyboard.Backends.Eto
{
    internal sealed class Device : IKeyboardDevice
    {
        private readonly object _lock = new object();
        private readonly bool[] _keys;
        private readonly bool[] _heldInHardware;
        private readonly bool[] _ignoredUntilReleased;
        private readonly IKeyboardEventSource _eventSource;
        private readonly IHardwareKeys? _hardware;
        private bool _suspended;
        private bool _disposed;

        public Device(IKeyboardEventSource eventSource, IHardwareKeys? hardware = null)
        {
            _eventSource = eventSource ?? throw new ArgumentNullException(nameof(eventSource));
            _hardware = hardware;
            _keys = new bool[256];
            _heldInHardware = new bool[_keys.Length];
            _ignoredUntilReleased = new bool[_keys.Length];
            _eventSource.KeyDown += OnKeyDown;
            _eventSource.KeyUp += OnKeyUp;
        }

        public bool TryPopulateState(InputState state)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            lock (_lock)
            {
                if (_disposed)
                    return false;

                for (var i = 0; i < _keys.Length; i++)
                {
                    if (IsHeld(i))
                        state.Set((InputKey)i, true);
                }
            }

            return true;
        }

        public bool IsDown(InputKey key)
        {
            var index = (int)key;
            if (index < 0 || index >= _keys.Length)
                return false;

            lock (_lock)
            {
                if (_disposed)
                    return false;
                return IsHeld(index);
            }
        }

        public bool IsAnyKeyHeld(bool ignoreModifiers)
        {
            lock (_lock)
            {
                if (_disposed)
                    return false;

                for (var i = 0; i < _keys.Length; i++)
                {
                    if (!IsHeld(i))
                        continue;
                    if (ignoreModifiers && IsModifier((InputKey)i))
                        continue;
                    return true;
                }
            }

            return false;
        }

        public void Suspend()
        {
            lock (_lock)
            {
                _suspended = true;
                ClearKeys();
            }
        }

        public void ResetHeldState()
        {
            lock (_lock)
            {
                if (_disposed)
                    return;
                ClearKeys();
            }
        }

        public void Resume()
        {
            lock (_lock)
            {
                _suspended = false;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed)
                    return;
                _disposed = true;
                ClearKeys();
            }

            _eventSource.KeyDown -= OnKeyDown;
            _eventSource.KeyUp -= OnKeyUp;
        }

        private void OnKeyDown(InputKey key)
        {
            var index = (int)key;
            if (index <= 0 || index >= _keys.Length)
                return;

            lock (_lock)
            {
                if (_disposed || _suspended)
                    return;
                _keys[index] = true;
            }
        }

        private void OnKeyUp(InputKey key)
        {
            var index = (int)key;
            if (index <= 0 || index >= _keys.Length)
                return;

            lock (_lock)
            {
                if (_disposed)
                    return;
                _keys[index] = false;
            }
        }

        private void ClearKeys()
        {
            for (var i = 0; i < _keys.Length; i++)
            {
                _keys[i] = false;
                IgnoreHardwareUntilReleased(i);
            }
        }

        // The events decide, except where the hardware can put right what they missed. It can say a key
        // has been let go of, and it can say a key is down that no event mentioned.
        private bool IsHeld(int index)
        {
            if (_suspended || _hardware == null)
                return _keys[index];

            if (!_eventSource.HasKeyboardFocus)
            {
                IgnoreHardwareUntilReleased(index);
                return _keys[index];
            }

            if (!_hardware.TryRead((InputKey)index, out var down))
                return _keys[index];

            if (!down)
            {
                _keys[index] = false;
                _heldInHardware[index] = false;
                _ignoredUntilReleased[index] = false;
                return false;
            }

            if (_ignoredUntilReleased[index])
                return _keys[index];

            // An arrow pressed as part of a screen reader command is not for the game, even if the rest
            // of the command is let go of first.
            if (!_keys[index] && !_heldInHardware[index] && _hardware.ScreenReaderKeysHeld)
            {
                _ignoredUntilReleased[index] = true;
                return false;
            }

            _heldInHardware[index] = true;
            return true;
        }

        // A key still down from before the game was listening is not a new press.
        private void IgnoreHardwareUntilReleased(int index)
        {
            _heldInHardware[index] = false;
            _ignoredUntilReleased[index] = true;
        }

        private static bool IsModifier(InputKey key)
        {
            return key == InputKey.LeftControl ||
                   key == InputKey.RightControl ||
                   key == InputKey.LeftShift ||
                   key == InputKey.RightShift ||
                   key == InputKey.LeftAlt ||
                   key == InputKey.RightAlt;
        }

    }
}
