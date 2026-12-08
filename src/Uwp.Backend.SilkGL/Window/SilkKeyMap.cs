#nullable enable

using Silk.NET.Input;
using UnityEngine;

namespace Uwp.Backend.SilkGL.Window;

/// <summary>
/// Maps Silk.NET keyboard and mouse identifiers to Unity's <see cref="KeyCode"/> values.
/// Keys with no Unity equivalent map to <see cref="KeyCode.None"/> and are ignored by the input source.
/// </summary>
public static class SilkKeyMap
{
    /// <summary>Maps a Silk keyboard key to a Unity <see cref="KeyCode"/>.</summary>
    public static KeyCode ToKeyCode(Key key) => ToKeyCode(key, OperatingSystem.IsWindows());

    internal static KeyCode ToKeyCode(Key key, bool isWindows)
    {
        switch (key)
        {
            case >= Key.A and <= Key.Z:
                return (KeyCode)('a' + (key - Key.A));
            case >= Key.Number0 and <= Key.Number9:
                return (KeyCode)(KeyCode.Alpha0 + (key - Key.Number0));
            case >= Key.Keypad0 and <= Key.Keypad9:
                return (KeyCode)(KeyCode.Keypad0 + (key - Key.Keypad0));
            case >= Key.F1 and <= Key.F15:
                return (KeyCode)(KeyCode.F1 + (key - Key.F1));
        }

        return key switch
        {
            Key.Space => KeyCode.Space,
            Key.Apostrophe => KeyCode.Quote,
            Key.Comma => KeyCode.Comma,
            Key.Minus => KeyCode.Minus,
            Key.Period => KeyCode.Period,
            Key.Slash => KeyCode.Slash,
            Key.Semicolon => KeyCode.Semicolon,
            Key.Equal => KeyCode.Equals,
            Key.LeftBracket => KeyCode.LeftBracket,
            Key.BackSlash => KeyCode.Backslash,
            Key.RightBracket => KeyCode.RightBracket,
            Key.GraveAccent => KeyCode.BackQuote,

            Key.Escape => KeyCode.Escape,
            Key.Enter => KeyCode.Return,
            Key.Tab => KeyCode.Tab,
            Key.Backspace => KeyCode.Backspace,
            Key.Insert => KeyCode.Insert,
            Key.Delete => KeyCode.Delete,
            Key.Right => KeyCode.RightArrow,
            Key.Left => KeyCode.LeftArrow,
            Key.Down => KeyCode.DownArrow,
            Key.Up => KeyCode.UpArrow,
            Key.PageUp => KeyCode.PageUp,
            Key.PageDown => KeyCode.PageDown,
            Key.Home => KeyCode.Home,
            Key.End => KeyCode.End,
            Key.CapsLock => KeyCode.CapsLock,
            Key.ScrollLock => KeyCode.ScrollLock,
            Key.NumLock => KeyCode.Numlock,
            Key.PrintScreen => KeyCode.Print,
            Key.Pause => KeyCode.Pause,

            Key.KeypadDecimal => KeyCode.KeypadPeriod,
            Key.KeypadDivide => KeyCode.KeypadDivide,
            Key.KeypadMultiply => KeyCode.KeypadMultiply,
            Key.KeypadSubtract => KeyCode.KeypadMinus,
            Key.KeypadAdd => KeyCode.KeypadPlus,
            Key.KeypadEnter => KeyCode.KeypadEnter,
            Key.KeypadEqual => KeyCode.KeypadEquals,

            Key.ShiftLeft => KeyCode.LeftShift,
            Key.ShiftRight => KeyCode.RightShift,
            Key.ControlLeft => KeyCode.LeftControl,
            Key.ControlRight => KeyCode.RightControl,
            Key.AltLeft => KeyCode.LeftAlt,
            Key.AltRight => KeyCode.RightAlt,
            Key.SuperLeft => isWindows ? KeyCode.LeftWindows : KeyCode.LeftCommand,
            Key.SuperRight => isWindows ? KeyCode.RightWindows : KeyCode.RightCommand,
            Key.Menu => KeyCode.Menu,

            _ => KeyCode.None,
        };
    }

    /// <summary>
    /// Maps a Silk mouse button to Unity's button key (Unity: 0 left, 1 right, 2 middle, 3..6 extra buttons).
    /// Returns <see cref="KeyCode.None"/> for buttons Unity has no code for.
    /// </summary>
    public static KeyCode ToMouseKeyCode(MouseButton button)
    {
        return button switch
        {
            MouseButton.Left => KeyCode.Mouse0,
            MouseButton.Right => KeyCode.Mouse1,
            MouseButton.Middle => KeyCode.Mouse2,
            MouseButton.Button4 => KeyCode.Mouse3,
            MouseButton.Button5 => KeyCode.Mouse4,
            MouseButton.Button6 => KeyCode.Mouse5,
            MouseButton.Button7 => KeyCode.Mouse6,
            _ => KeyCode.None,
        };
    }
}
