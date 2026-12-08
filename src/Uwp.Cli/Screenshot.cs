#nullable enable

using System;
using System.IO;

namespace Uwp.Cli;

/// <summary>
/// Implements <c>uwp screenshot &lt;bundle.unity3d&gt; [--frames N] [-o out.png] [--level N] [--width W] [--height H] [--verbose]</c>:
/// runs N fixed steps in a hidden window (OpenGL 3.3 core, FBO target), reads the final frame back and writes a PNG.
/// </summary>
public static class ScreenshotCommand
{
    public const string Usage = "uwp screenshot <bundle.unity3d> [--frames N] [-o out.png] [--level N] [--width W] [--height H] [--verbose]";

    private const int DefaultFrames = 60;

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        if (!PlayerArgs.TryParse(args, Usage, allowOutput: true, out PlayerArgs parsed, stderr))
        {
            return 1;
        }

        parsed.Frames ??= DefaultFrames;
        string output = parsed.Output ?? Path.GetFileNameWithoutExtension(parsed.BundlePath) + "-screenshot.png";
        string? dir = Path.GetDirectoryName(Path.GetFullPath(output));
        if (dir is not null && !Directory.Exists(dir))
        {
            stderr.WriteLine($"Error: output directory does not exist: {dir}");
            return 1;
        }

        parsed.Output = Path.GetFullPath(output);
        int code = PlayCommand.Execute(parsed, stdout, stderr, offscreen: true);
        if (code == 0)
        {
            stdout.WriteLine($"Wrote {parsed.Output} ({parsed.Width}x{parsed.Height}, {parsed.Frames} frame(s))");
        }

        return code;
    }
}
