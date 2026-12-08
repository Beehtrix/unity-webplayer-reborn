#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Uwp.Runtime.Player.Headless;

/// <summary>
/// Collects engine log output and user exceptions for one headless run. Exceptions are de-duplicated by
/// type, message, game frame and behaviour type; each bucket keeps its first/last frame and a count.
/// </summary>
internal sealed class DiagnosticsRecorder
{
    private sealed class ExceptionBucket
    {
        public string Type = string.Empty;
        public string Message = string.Empty;
        public string? GameFrame;
        public string? BehaviourType;
        public string Origin = string.Empty;
        public int First;
        public int Last;
        public int Count;
    }

    private readonly int _maxLogs;
    private readonly Action<string>? _echo;
    private readonly List<LogRecord> _logs = new();
    private readonly Dictionary<string, int> _logCounts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ExceptionBucket> _buckets = new(StringComparer.Ordinal);
    private readonly List<ExceptionBucket> _order = new();

    public DiagnosticsRecorder(int maxLogs, Action<string>? echo)
    {
        _maxLogs = maxLogs;
        _echo = echo;
    }

    /// <summary>Frame number stamped on records (set by the loop).</summary>
    public int Frame { get; set; }

    /// <summary>Loop phase stamped as the origin of exceptions (set by the loop).</summary>
    public string Phase { get; set; } = "boot";

    public int LogTotal { get; private set; }
    public int ExceptionTotal { get; private set; }

    /// <summary>Entry point for the shim's Debug sink.</summary>
    public void OnEngineLog(LogType type, string message, UnityEngine.Object? context)
    {
        string? behaviour = BehaviourTypeOf(context);
        string text = message ?? string.Empty;
        if (type == LogType.Exception)
        {
            RecordException(text, behaviour, Phase);
            return;
        }

        AddLog(type.ToString(), text, behaviour);
    }

    /// <summary>A loop-generated error (bad LoadLevel, etc.), recorded as a log line.</summary>
    public void Error(string message) => AddLog("Error", message, null);

    /// <summary>A fault that escaped a loop phase. Recorded as an exception with origin "loop:&lt;phase&gt;".</summary>
    public void RecordLoopFault(Exception ex, string phase) =>
        RecordException(ex.ToString(), null, "loop:" + phase);

    private void RecordException(string text, string? behaviourType, string origin)
    {
        (string type, string message, string? frame) = ParseException(text);
        ExceptionTotal++;

        // The frame is informational: reflection-invoked and direct calls render different stack frames
        // for the same throw, so the key is type + message + behaviour + origin.
        string key = string.Join("\u001f", type, message, behaviourType ?? string.Empty, origin);
        if (!_buckets.TryGetValue(key, out ExceptionBucket? bucket))
        {
            bucket = new ExceptionBucket
            {
                Type = type,
                Message = message,
                GameFrame = frame,
                BehaviourType = behaviourType,
                Origin = origin,
                First = Frame,
            };
            _buckets[key] = bucket;
            _order.Add(bucket);
        }

        bucket.Count++;
        bucket.Last = Frame;

        _echo?.Invoke($"[Exception] frame {Frame} ({origin}): {type}: {message}" +
                      (frame is null ? string.Empty : $" at {frame}"));
    }

    private void AddLog(string type, string text, string? behaviourType)
    {
        LogTotal++;
        _logCounts.TryGetValue(type, out int n);
        _logCounts[type] = n + 1;
        if (_logs.Count < _maxLogs)
        {
            _logs.Add(new LogRecord(Frame, type, text, behaviourType));
        }

        _echo?.Invoke($"[{type}] frame {Frame}: {text}");
    }

    public IReadOnlyList<LogRecord> Logs() => _logs.ToArray();

    public IReadOnlyDictionary<string, int> LogCounts() => new Dictionary<string, int>(_logCounts, StringComparer.Ordinal);

    public IReadOnlyList<ExceptionRecord> Exceptions() =>
        _order.Select(b => new ExceptionRecord(b.Type, b.Message, b.GameFrame, b.BehaviourType, b.Origin, b.First, b.Last, b.Count))
            .ToArray();

    private static string? BehaviourTypeOf(UnityEngine.Object? context)
    {
        if (context is MonoBehaviour mb) return mb.GetType().FullName;
        return context is null ? null : context.GetType().Name;
    }

    /// <summary>
    /// Splits <c>Exception.ToString()</c> into type, message and the top frame that is not engine or runtime code.
    /// Engine frames are skipped so the reported frame is the game method that called into the engine.
    /// </summary>
    internal static (string Type, string Message, string? GameFrame) ParseException(string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        string first = lines.Length > 0 ? lines[0].Trim() : string.Empty;

        string type = first;
        string message = string.Empty;
        int sep = first.IndexOf(": ", StringComparison.Ordinal);
        if (sep > 0)
        {
            type = first.Substring(0, sep);
            message = first.Substring(sep + 2);
        }

        string? gameFrame = null;
        string? fallback = null;
        foreach (string raw in lines.Skip(1))
        {
            string line = raw.Trim();
            if (!line.StartsWith("at ", StringComparison.Ordinal)) continue;

            string method = line.Substring(3);
            int inIndex = method.IndexOf(" in ", StringComparison.Ordinal);
            if (inIndex > 0) method = method.Substring(0, inIndex);

            // Reflection invoke stubs stand in for the target method: "InvokeStub_Type.Method(Object, ...)".
            const string stub = "InvokeStub_";
            if (method.StartsWith(stub, StringComparison.Ordinal))
            {
                int paren = method.IndexOf('(', stub.Length);
                method = method.Substring(stub.Length, (paren < 0 ? method.Length : paren) - stub.Length) + "()";
            }

            fallback ??= method;
            if (IsEngineFrame(method)) continue;

            gameFrame = method;
            break;
        }

        return (type, message, gameFrame ?? (fallback is null ? null : "(engine) " + fallback));
    }

    private static bool IsEngineFrame(string method) =>
        method.StartsWith("UnityEngine.", StringComparison.Ordinal) ||
        method.StartsWith("System.", StringComparison.Ordinal) ||
        method.StartsWith("Microsoft.", StringComparison.Ordinal) ||
        method.StartsWith("Uwp.Runtime.", StringComparison.Ordinal) ||
        method.StartsWith("Uwp.Formats.", StringComparison.Ordinal) ||
        method.StartsWith("Uwp.Cli.", StringComparison.Ordinal);
}
