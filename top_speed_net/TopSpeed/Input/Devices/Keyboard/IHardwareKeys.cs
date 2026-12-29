namespace TopSpeed.Input.Devices.Keyboard
{
    /// <summary>
    /// Reports keys as they physically are, whether or not their events reached the game.
    /// </summary>
    internal interface IHardwareKeys
    {
        /// <summary>False for a key this does not speak for, which leaves it to the keyboard events.</summary>
        bool TryRead(InputKey key, out bool down);

        /// <summary>Whether the keys that start a screen reader command are being held.</summary>
        bool ScreenReaderKeysHeld { get; }
    }
}
