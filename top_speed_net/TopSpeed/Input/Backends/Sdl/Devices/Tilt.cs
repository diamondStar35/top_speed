using TS.Sdl.Input;

namespace TopSpeed.Input.Backends.Sdl
{
    internal sealed partial class Device
    {
        private readonly float[] _acceleration = new float[3];
        private bool _tiltRequested;
        private bool _accelerometerEnabled;

        public int? ReadTiltSteering(bool enabled)
        {
            if (_gamepad == null || IsRacingWheel)
                return null;

            const SensorType sensor = SensorType.Accelerometer;
            if (_tiltRequested != enabled)
            {
                _tiltRequested = enabled;
                if (enabled)
                {
                    _accelerometerEnabled = _gamepad.HasSensor(sensor) && _gamepad.SetSensorEnabled(sensor, true);
                    // Read after SDL has had a chance to pump a fresh sample.
                    return _accelerometerEnabled ? 0 : null;
                }
                else if (_accelerometerEnabled)
                {
                    _gamepad.SetSensorEnabled(sensor, false);
                    _accelerometerEnabled = false;
                }
            }

            if (!_accelerometerEnabled || !_gamepad.TryGetSensorData(sensor, _acceleration))
                return null;

            return TiltSteering.Read(_acceleration[0], _acceleration[1], _acceleration[2]);
        }
    }
}
