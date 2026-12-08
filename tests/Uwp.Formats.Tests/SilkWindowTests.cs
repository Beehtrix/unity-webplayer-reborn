#nullable enable

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Silk.NET.Input;
using Uwp.Backend.SilkGL.Window;
using Uwp.Cli;
using UnityEngine;

namespace Uwp.Formats.Tests;

/// <summary>Key mapping, the window input source, PNG encoding and the offscreen GL path (skipped without GL).</summary>
public class SilkWindowTests
{
    // ---- key mapping ----

    [Theory]
    [InlineData(Key.A, KeyCode.A)]
    [InlineData(Key.Z, KeyCode.Z)]
    [InlineData(Key.Number0, KeyCode.Alpha0)]
    [InlineData(Key.Number9, KeyCode.Alpha9)]
    [InlineData(Key.Keypad0, KeyCode.Keypad0)]
    [InlineData(Key.Keypad9, KeyCode.Keypad9)]
    [InlineData(Key.F1, KeyCode.F1)]
    [InlineData(Key.F15, KeyCode.F15)]
    [InlineData(Key.Space, KeyCode.Space)]
    [InlineData(Key.Enter, KeyCode.Return)]
    [InlineData(Key.Escape, KeyCode.Escape)]
    [InlineData(Key.Tab, KeyCode.Tab)]
    [InlineData(Key.Backspace, KeyCode.Backspace)]
    [InlineData(Key.Left, KeyCode.LeftArrow)]
    [InlineData(Key.Right, KeyCode.RightArrow)]
    [InlineData(Key.Up, KeyCode.UpArrow)]
    [InlineData(Key.Down, KeyCode.DownArrow)]
    [InlineData(Key.ShiftLeft, KeyCode.LeftShift)]
    [InlineData(Key.ShiftRight, KeyCode.RightShift)]
    [InlineData(Key.ControlLeft, KeyCode.LeftControl)]
    [InlineData(Key.ControlRight, KeyCode.RightControl)]
    [InlineData(Key.AltLeft, KeyCode.LeftAlt)]
    [InlineData(Key.AltRight, KeyCode.RightAlt)]
    [InlineData(Key.SuperLeft, KeyCode.LeftCommand)]
    [InlineData(Key.SuperRight, KeyCode.RightCommand)]
    [InlineData(Key.Apostrophe, KeyCode.Quote)]
    [InlineData(Key.GraveAccent, KeyCode.BackQuote)]
    [InlineData(Key.BackSlash, KeyCode.Backslash)]
    [InlineData(Key.Equal, KeyCode.Equals)]
    [InlineData(Key.KeypadEnter, KeyCode.KeypadEnter)]
    [InlineData(Key.KeypadDecimal, KeyCode.KeypadPeriod)]
    [InlineData(Key.NumLock, KeyCode.Numlock)]
    [InlineData(Key.PrintScreen, KeyCode.Print)]
    public void SilkKeysMapToUnityKeyCodes(Key key, KeyCode expected)
    {
        Assert.Equal(expected, SilkKeyMap.ToKeyCode(key));
    }

    [Theory]
    [InlineData(Key.Unknown)]
    [InlineData(Key.World1)]
    [InlineData(Key.F25)]
    public void KeysWithoutUnityEquivalentMapToNone(Key key)
    {
        Assert.Equal(KeyCode.None, SilkKeyMap.ToKeyCode(key));
    }

    [Fact]
    public void AllLettersAndDigitsMapContiguously()
    {
        for (int i = 0; i < 26; i++)
        {
            Assert.Equal((KeyCode)('a' + i), SilkKeyMap.ToKeyCode(Key.A + i));
        }

        for (int i = 0; i < 10; i++)
        {
            Assert.Equal((KeyCode)(KeyCode.Alpha0 + i), SilkKeyMap.ToKeyCode(Key.Number0 + i));
        }
    }

    [Theory]
    [InlineData(MouseButton.Left, KeyCode.Mouse0)]
    [InlineData(MouseButton.Right, KeyCode.Mouse1)]
    [InlineData(MouseButton.Middle, KeyCode.Mouse2)]
    [InlineData(MouseButton.Button4, KeyCode.Mouse3)]
    [InlineData(MouseButton.Button7, KeyCode.Mouse6)]
    [InlineData(MouseButton.Button8, KeyCode.None)]
    public void MouseButtonsMapToUnityMouseKeys(MouseButton button, KeyCode expected)
    {
        Assert.Equal(expected, SilkKeyMap.ToMouseKeyCode(button));
    }

    // ---- window input source: snapshot and edge logic ----

    [Fact]
    public void HeldKeyIsVisibleOnlyInCapturedSnapshot()
    {
        var src = new WindowInputSource();
        src.KeyDown(KeyCode.W);
        Assert.False(src.IsKeyHeld(KeyCode.W), "nothing is visible before Capture");

        src.Capture();
        Assert.True(src.IsKeyHeld(KeyCode.W));

        src.KeyUp(KeyCode.W);
        Assert.True(src.IsKeyHeld(KeyCode.W), "release is not visible until the next Capture");

        src.Capture();
        Assert.False(src.IsKeyHeld(KeyCode.W));
    }

    [Fact]
    public void TapBetweenCapturesIsReportedHeldForOneSnapshot()
    {
        var src = new WindowInputSource();
        src.KeyDown(KeyCode.Space);
        src.KeyUp(KeyCode.Space);

        src.Capture();
        Assert.True(src.IsKeyHeld(KeyCode.Space), "a tap must not be lost");

        src.Capture();
        Assert.False(src.IsKeyHeld(KeyCode.Space));
    }

    [Fact]
    public void RepeatedKeyDownDoesNotRelatchWhileHeld()
    {
        var src = new WindowInputSource();
        src.KeyDown(KeyCode.A);
        src.Capture();
        src.KeyDown(KeyCode.A); // key repeat from the OS
        src.Capture();
        Assert.True(src.IsKeyHeld(KeyCode.A));
    }

    [Fact]
    public void MouseDeltaAccumulatesAndResetsPerCapture()
    {
        var src = new WindowInputSource();
        src.MouseMoved(100, 100);
        src.Capture();
        src.MouseMoved(110, 95);
        src.MouseMoved(120, 90);
        src.Capture();

        Assert.Equal(120f, src.MouseX);
        Assert.Equal(90f, src.MouseY);
        Assert.Equal(20f, src.MouseDeltaX);
        Assert.Equal(-10f, src.MouseDeltaY);

        src.Capture();
        Assert.Equal(0f, src.MouseDeltaX);
        Assert.Equal(0f, src.MouseDeltaY);
        Assert.Equal(120f, src.MouseX);
    }

    [Fact]
    public void ScrollAndTextAreConsumedByCapture()
    {
        var src = new WindowInputSource();
        src.Scrolled(1.5f);
        src.Scrolled(0.5f);
        src.TextTyped('h');
        src.TextTyped('i');
        src.Capture();

        Assert.Equal(2f, src.ScrollDelta);
        Assert.Equal("hi", src.InputString);

        src.Capture();
        Assert.Equal(0f, src.ScrollDelta);
        Assert.Equal(string.Empty, src.InputString);
    }

    [Fact]
    public void ReleaseAllClearsStuckKeys()
    {
        var src = new WindowInputSource();
        src.KeyDown(KeyCode.LeftShift);
        src.Capture();
        src.ReleaseAll();
        src.Capture();
        Assert.False(src.IsKeyHeld(KeyCode.LeftShift));
    }

    [Fact]
    public void ShimInputReportsPressAndReleaseEdgesFromTheSource()
    {
        var src = new WindowInputSource();
        try
        {
            Input.SetSource(src);

            src.KeyDown(KeyCode.Mouse0);
            src.Capture();
            Input.BeginFrame();
            Assert.True(Input.GetMouseButtonDown(0));
            Assert.True(Input.GetMouseButton(0));

            src.KeyUp(KeyCode.Mouse0);
            src.Capture();
            Input.BeginFrame();
            Assert.False(Input.GetMouseButtonDown(0));
            Assert.True(Input.GetMouseButtonUp(0));
            Assert.False(Input.GetMouseButton(0));
        }
        finally
        {
            Input.SetSource(null);
        }
    }

    [Fact]
    public void ShimMousePositionIsBottomLeftOriginAgainstScreenHeight()
    {
        var src = new WindowInputSource();
        try
        {
            Screen.SetSize(960, 600);
            Input.SetSource(src);
            src.MouseMoved(10, 50); // top-left origin, window points
            src.Capture();
            Input.BeginFrame();
            Assert.Equal(new Vector3(10f, 550f, 0f), Input.mousePosition);
        }
        finally
        {
            Input.SetSource(null);
        }
    }

    // ---- PNG encoder ----

    [Fact]
    public void PngWriterEncodesValidRgbaImage()
    {
        byte[] rgba =
        {
            255, 0, 0, 255,   0, 255, 0, 255,
            0, 0, 255, 255,   255, 255, 255, 128,
        };
        using var ms = new MemoryStream();
        PngWriter.Write(ms, 2, 2, rgba);
        byte[] png = ms.ToArray();

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
        Assert.Equal(6, png[25]); // RGBA

        // IEND CRC is a fixed constant.
        Assert.Equal(new byte[] { 0xAE, 0x42, 0x60, 0x82 }, png[^4..]);

        byte[] idat = ReadChunk(png, "IDAT");
        using var inflated = new MemoryStream();
        using (var z = new ZLibStream(new MemoryStream(idat), CompressionMode.Decompress))
        {
            z.CopyTo(inflated);
        }

        byte[] scan = inflated.ToArray();
        Assert.Equal(2 * (1 + 8), scan.Length);
        Assert.Equal(0, scan[0]);
        Assert.Equal(rgba[0..8], scan[1..9]);
        Assert.Equal(0, scan[9]);
        Assert.Equal(rgba[8..16], scan[10..18]);
    }

    [Fact]
    public void PngWriterRejectsWrongDataLength()
    {
        using var ms = new MemoryStream();
        Assert.Throws<ArgumentException>(() => PngWriter.Write(ms, 2, 2, new byte[4]));
    }

    private static byte[] ReadChunk(byte[] png, string type)
    {
        int i = 8;
        while (i < png.Length)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(i, 4));
            string t = Encoding.ASCII.GetString(png, i + 4, 4);
            if (t == type) return png[(i + 8)..(i + 8 + len)];
            i += 12 + len;
        }

        throw new InvalidDataException($"no {type} chunk");
    }

    // ---- CLI wiring ----

    [Fact]
    public void ScreenshotAndPlayRequireABundleArgument()
    {
        using var err = new StringWriter();
        using var outw = new StringWriter();
        Assert.Equal(1, CliApp.Run(new[] { "screenshot" }, outw, err));
        Assert.Contains("required", err.ToString());

        using var err2 = new StringWriter();
        Assert.Equal(1, CliApp.Run(new[] { "play", "x.unity3d", "--frames" }, outw, err2));
        Assert.Contains("needs a value", err2.ToString());
    }

    // ---- offscreen GL readback ----
    // GLFW/Cocoa must run on the process main thread, and xunit runs tests off it (a test-thread
    // GLFW init deadlocks). So the GL check runs the real `uwp screenshot` in a child process, whose
    // main thread is the CLI's. It needs a local bundle (testdata is never committed) and a GL 3.3 core context;
    // it returns without asserting when either is missing.

    [Fact]
    public async Task OffscreenScreenshotOfBundleIsUniformOpaqueFrame()
    {
        string? root = FindRepoRoot();
        string? bundle = root is null ? null : Path.Combine(root, "testdata", "slender-eight-pages.unity3d");
        if (bundle is null || !File.Exists(bundle)) return;

        string uwpDll = typeof(CliApp).Assembly.Location;
        string dir = Path.Combine(Path.GetTempPath(), "uwp-silk-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string png = Path.Combine(dir, "shot.png");
            var psi = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            psi.ArgumentList.Add(uwpDll);
            foreach (string a in new[] { "screenshot", bundle, "--frames", "5", "--width", "64", "--height", "48", "-o", png })
                psi.ArgumentList.Add(a);

            using var proc = System.Diagnostics.Process.Start(psi)!;
            Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
            Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            try
            {
                await proc.WaitForExitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                proc.Kill(entireProcessTree: true);
                Assert.Fail("uwp screenshot did not finish within 120s");
            }

            string err = await stderrTask;
            if (proc.ExitCode != 0)
            {
                // No usable OpenGL 3.3 core context (headless CI, no display): nothing to verify.
                if (err.Contains("GLFW", StringComparison.OrdinalIgnoreCase) || err.Contains("OpenGL", StringComparison.OrdinalIgnoreCase)
                    || err.Contains("Platform", StringComparison.OrdinalIgnoreCase))
                    return;
                Assert.Fail($"uwp screenshot failed ({proc.ExitCode}): {err} {await stdoutTask}");
            }

            (int w, int h, byte[] pixels) = DecodeRgba(File.ReadAllBytes(png));
            Assert.Equal(64, w);
            Assert.Equal(48, h);

            // The frame is a solid clear: every pixel identical and opaque.
            for (int i = 4; i < pixels.Length; i += 4)
            {
                Assert.Equal(pixels[0], pixels[i]);
                Assert.Equal(pixels[1], pixels[i + 1]);
                Assert.Equal(pixels[2], pixels[i + 2]);
            }

            Assert.Equal(255, pixels[3]);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string? FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "testdata"))) return dir.FullName;
        }

        return null;
    }

    /// <summary>Decodes the 8-bit RGBA PNG this encoder writes (filter 0 rows only).</summary>
    private static (int W, int H, byte[] Pixels) DecodeRgba(byte[] png)
    {
        int w = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4));
        int h = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
        using var inflated = new MemoryStream();
        using (var z = new ZLibStream(new MemoryStream(ReadChunk(png, "IDAT")), CompressionMode.Decompress))
        {
            z.CopyTo(inflated);
        }

        byte[] scan = inflated.ToArray();
        int stride = w * 4;
        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            Assert.Equal(0, scan[y * (stride + 1)]);
            Array.Copy(scan, y * (stride + 1) + 1, pixels, y * stride, stride);
        }

        return (w, h, pixels);
    }
}
