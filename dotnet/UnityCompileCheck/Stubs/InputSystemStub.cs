// Minimal compile-time stand-in for the parts of com.unity.inputsystem used by the game.
// Only used by RuntimeCheckInputSystem.csproj; inside Unity the real package is referenced.
// Signatures mirror Input System 1.x.
namespace UnityEngine.InputSystem.Controls
{
    public abstract class InputControl { public string name => ""; }
    public abstract class InputControl<TValue> : InputControl where TValue : struct
    {
        public TValue ReadValue() => default;
    }
    public class AxisControl : InputControl<float> { }
    public class ButtonControl : AxisControl
    {
        public bool isPressed => false;
        public bool wasPressedThisFrame => false;
        public bool wasReleasedThisFrame => false;
    }
    public class KeyControl : ButtonControl { }
    public class AnyKeyControl : ButtonControl { }
    public class Vector2Control : InputControl<UnityEngine.Vector2>
    {
        public AxisControl x = null;
        public AxisControl y = null;
    }
    public class StickControl : Vector2Control
    {
        public ButtonControl up = null, down = null, left = null, right = null;
    }
    public class DpadControl : Vector2Control
    {
        public ButtonControl up = null, down = null, left = null, right = null;
    }
}

namespace UnityEngine.InputSystem
{
    using UnityEngine.InputSystem.Controls;

    public enum Key
    {
        None, Space, Enter, Tab, Backquote, Quote, Semicolon, Comma, Period, Slash, Backslash,
        LeftBracket, RightBracket, Minus, Equals,
        A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
        Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9, Digit0,
        LeftShift, RightShift, LeftAlt, RightAlt, LeftCtrl, RightCtrl, LeftMeta, RightMeta,
        ContextMenu, Escape, LeftArrow, RightArrow, UpArrow, DownArrow, Backspace,
        PageDown, PageUp, Home, End, Insert, Delete, CapsLock, NumLock, PrintScreen, ScrollLock, Pause,
        NumpadEnter, NumpadDivide, NumpadMultiply, NumpadPlus, NumpadMinus, NumpadPeriod, NumpadEquals,
        Numpad0, Numpad1, Numpad2, Numpad3, Numpad4, Numpad5, Numpad6, Numpad7, Numpad8, Numpad9,
        F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12
    }

    public class InputDevice { }

    public class Keyboard : InputDevice
    {
        public static Keyboard current => null;
        public KeyControl this[Key key] => null;
        public AnyKeyControl anyKey => null;
    }

    public class Pointer : InputDevice
    {
        public Vector2Control position => null;
        public Vector2Control delta => null;
    }

    public class Mouse : Pointer
    {
        public static Mouse current => null;
        public Vector2Control scroll => null;
        public ButtonControl leftButton => null;
        public ButtonControl rightButton => null;
        public ButtonControl middleButton => null;
    }

    public class Gamepad : InputDevice
    {
        public static Gamepad current => null;
        public StickControl leftStick => null;
        public StickControl rightStick => null;
        public DpadControl dpad => null;
        public ButtonControl buttonSouth => null;
        public ButtonControl buttonEast => null;
        public ButtonControl buttonWest => null;
        public ButtonControl buttonNorth => null;
        public ButtonControl leftShoulder => null;
        public ButtonControl rightShoulder => null;
        public ButtonControl leftTrigger => null;
        public ButtonControl rightTrigger => null;
        public ButtonControl startButton => null;
        public ButtonControl selectButton => null;
        public ButtonControl leftStickButton => null;
        public ButtonControl rightStickButton => null;
        public void SetMotorSpeeds(float lowFrequency, float highFrequency) { }
        public void PauseHaptics() { }
        public void ResumeHaptics() { }
        public void ResetHaptics() { }
    }
}
