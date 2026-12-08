#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Uwp.Backend.SilkGL.Window;

/// <summary>
/// Device-state source fed by window events and read by <c>UnityEngine.Input</c> once per frame.
/// <para>
/// Events arrive on the window thread at any time. <see cref="Capture"/> is called once per frame before
/// <c>PlayerLoop.Step</c>; it freezes a snapshot that the shim reads during that step. Key presses that happen
/// and end between two captures are still reported as held for exactly one snapshot, so a quick tap is never
/// lost to the shim's edge detection. Mouse deltas, scroll and typed text are per-snapshot accumulators.
/// </para>
/// </summary>
internal sealed class WindowInputSource : IInputSource
{
    private readonly object _sync = new();
    private readonly HashSet<KeyCode> _down = new();       // physically held now
    private readonly HashSet<KeyCode> _pressedSince = new(); // went down since the last capture

    private HashSet<KeyCode> _snapHeld = new();
    private float _mouseX, _mouseY;
    private float _snapMouseX, _snapMouseY, _snapDeltaX, _snapDeltaY, _snapScroll;
    private bool _haveMouse;
    private float _pendingDeltaX, _pendingDeltaY, _pendingScroll;
    private readonly StringBuilder _pendingText = new();
    private string _snapText = string.Empty;

    /// <summary>Key down event (Unity key code). <see cref="KeyCode.None"/> is ignored.</summary>
    public void KeyDown(KeyCode key)
    {
        if (key == KeyCode.None) return;
        lock (_sync)
        {
            if (_down.Add(key)) _pressedSince.Add(key);
        }
    }

    public void KeyUp(KeyCode key)
    {
        if (key == KeyCode.None) return;
        lock (_sync) { _down.Remove(key); }
    }

    /// <summary>Mouse position in framebuffer pixels, top-left origin.</summary>
    public void MouseMoved(float x, float y)
    {
        lock (_sync)
        {
            if (_haveMouse)
            {
                _pendingDeltaX += x - _mouseX;
                _pendingDeltaY += y - _mouseY;
            }

            _mouseX = x;
            _mouseY = y;
            _haveMouse = true;
        }
    }

    /// <summary>Scroll wheel delta (positive = scroll up).</summary>
    public void Scrolled(float delta)
    {
        lock (_sync) { _pendingScroll += delta; }
    }

    /// <summary>Text typed since the last capture.</summary>
    public void TextTyped(char c)
    {
        lock (_sync) { _pendingText.Append(c); }
    }

    /// <summary>Releases every key (e.g. when the window loses focus), so nothing stays stuck down.</summary>
    public void ReleaseAll()
    {
        lock (_sync)
        {
            _down.Clear();
            _pressedSince.Clear();
        }
    }

    /// <summary>Freezes the state the next PlayerLoop step will observe.</summary>
    public void Capture()
    {
        lock (_sync)
        {
            _snapHeld.Clear();
            _snapHeld.UnionWith(_down);
            _snapHeld.UnionWith(_pressedSince);
            _pressedSince.Clear();

            _snapMouseX = _mouseX;
            _snapMouseY = _mouseY;
            _snapDeltaX = _pendingDeltaX;
            _snapDeltaY = _pendingDeltaY;
            _snapScroll = _pendingScroll;
            _pendingDeltaX = _pendingDeltaY = _pendingScroll = 0f;

            _snapText = _pendingText.ToString();
            _pendingText.Clear();
        }
    }

    // ---- IInputSource (reads the frozen snapshot) ----

    public bool IsKeyHeld(KeyCode key)
    {
        lock (_sync) { return _snapHeld.Contains(key); }
    }

    public float MouseX { get { lock (_sync) { return _snapMouseX; } } }
    public float MouseY { get { lock (_sync) { return _snapMouseY; } } }
    public float MouseDeltaX { get { lock (_sync) { return _snapDeltaX; } } }
    public float MouseDeltaY { get { lock (_sync) { return _snapDeltaY; } } }
    public float ScrollDelta { get { lock (_sync) { return _snapScroll; } } }
    public string InputString { get { lock (_sync) { return _snapText; } } }
    public Touch[] Touches => Array.Empty<Touch>();
    public Vector3 Acceleration => default;
    public float JoystickAxis(int joystick, int axis) => 0f;
}
