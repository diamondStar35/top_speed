using System;
using TopSpeed.Input;

namespace TopSpeed.Runtime
{
    internal interface IKeyboardEventSource
    {
        event Action<InputKey>? KeyDown;
        event Action<InputKey>? KeyUp;

        /// <summary>Whether keys pressed now are meant for the game, not another window or a text box.</summary>
        bool HasKeyboardFocus { get; }
    }
}
