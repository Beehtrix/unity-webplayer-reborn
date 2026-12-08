#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Uwp.Runtime.Player.Headless;

/// <summary>Routes engine Debug output into the run's <see cref="DiagnosticsRecorder"/>.</summary>
internal sealed class HeadlessDebugSink : IDebugSink
{
    private readonly DiagnosticsRecorder _recorder;

    public HeadlessDebugSink(DiagnosticsRecorder recorder)
    {
        _recorder = recorder;
    }

    public void Write(LogType type, string message, UnityEngine.Object context) =>
        _recorder.OnEngineLog(type, message, context);

    public void DrawLine(Vector3 start, Vector3 end, Color color, float duration)
    {
    }
}

/// <summary>Input with a fixed set of held keys and no pointer, touch or sensor activity.</summary>
internal sealed class HeadlessInputSource : IInputSource
{
    private readonly HashSet<KeyCode> _held;

    public HeadlessInputSource(IEnumerable<KeyCode> heldKeys)
    {
        _held = new HashSet<KeyCode>(heldKeys);
    }

    public bool IsKeyHeld(KeyCode key) => _held.Contains(key);
    public float MouseX => 0f;
    public float MouseY => 0f;
    public float MouseDeltaX => 0f;
    public float MouseDeltaY => 0f;
    public float ScrollDelta => 0f;
    public string InputString => string.Empty;
    public Touch[] Touches => Array.Empty<Touch>();
    public Vector3 Acceleration => default;
    public float JoystickAxis(int joystick, int axis) => 0f;
}

/// <summary>Application bridge: calls are recorded as host events; nothing leaves the process.</summary>
internal sealed class HeadlessApplicationHost : IApplicationHost
{
    private readonly PlayerLoop _loop;

    public HeadlessApplicationHost(PlayerLoop loop)
    {
        _loop = loop;
    }

    public void ExternalCall(string functionName, object[] args) =>
        _loop.NoteHostEvent($"ExternalCall {functionName} ({args.Length} args)");

    public void ExternalEval(string script) =>
        _loop.NoteHostEvent("ExternalEval ignored");

    public bool OpenURL(string url)
    {
        _loop.NoteHostEvent($"OpenURL refused (sandbox): {url}");
        return false;
    }

    public void Quit() => _loop.NoteHostEvent("Application.Quit requested");
}

/// <summary>Level loader that defers to <see cref="PlayerLoop"/>, which applies loads at end of frame.</summary>
internal sealed class HeadlessLevelLoader : ILevelLoader
{
    private readonly PlayerLoop _loop;

    public HeadlessLevelLoader(PlayerLoop loop)
    {
        _loop = loop;
    }

    public int LevelCount => _loop.LevelCount;
    public int LoadedLevel => _loop.CurrentLevel;
    public string LoadedLevelName => _loop.CurrentLevelName;
    public bool IsLoadingLevel => _loop.HasPendingLevel;

    public void Load(LevelLoadRequest request) => _loop.RequestLevel(request, null);

    public AsyncOperation LoadAsync(LevelLoadRequest request)
    {
        var op = new AsyncOperation();
        _loop.RequestLevel(request, op);
        return op;
    }

    public bool CanStreamedLevelBeLoaded(int index) => index >= 0 && index < _loop.LevelCount;

    public bool CanStreamedLevelBeLoaded(string name) => false;

    public float GetStreamProgressForLevel(int index) => CanStreamedLevelBeLoaded(index) ? 1f : 0f;

    public float GetStreamProgressForLevel(string name) => 0f;
}
