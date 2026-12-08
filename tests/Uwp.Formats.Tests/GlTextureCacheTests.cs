#nullable enable

using System;
using System.Threading;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Uwp.Backend.SilkGL.Textures;
using UE = UnityEngine;

namespace Uwp.Formats.Tests;

/// <summary>
/// Marks a test that requires a live OpenGL 3.3 core context. Explicitly skips in xUnit when running on
/// macOS off the main thread (unless UWP_GL_INLINE=1 is set by a main-thread harness) or on headless Linux
/// without DISPLAY/WAYLAND_DISPLAY, rather than silently returning and reporting a false pass.
/// </summary>
internal sealed class GlFactAttribute : FactAttribute
{
    public GlFactAttribute()
    {
        bool inline = Environment.GetEnvironmentVariable("UWP_GL_INLINE") == "1";
        if (OperatingSystem.IsMacOS() && !inline)
        {
            Skip = "GLFW on macOS requires the main thread (run via main-thread harness with UWP_GL_INLINE=1).";
        }
        else if (OperatingSystem.IsLinux() &&
                 string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) &&
                 string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            Skip = "No DISPLAY or WAYLAND_DISPLAY available for OpenGL window creation.";
        }
    }
}

/// <summary>
/// Real OpenGL upload + readback integration tests through a hidden GL 3.3 core window.
/// </summary>
public class GlTextureCacheTests
{
    private sealed class Ctx : IDisposable
    {
        public Ctx(IWindow window, GL gl)
        {
            Window = window;
            Gl = gl;
        }

        public IWindow Window { get; }
        public GL Gl { get; }

        public void Dispose() => Window.Dispose();
    }

    private static void RunWithGl(Action<Ctx> body)
    {
        if (Environment.GetEnvironmentVariable("UWP_GL_INLINE") == "1")
        {
            using Ctx inline = CreateContext();
            body(inline);
            return;
        }

        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                using Ctx ctx = CreateContext();
                body(ctx);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        { IsBackground = true };
        worker.Start();
        if (!worker.Join(TimeSpan.FromSeconds(20)))
            Assert.Fail("GL worker timed out waiting for OpenGL context creation.");
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static Ctx CreateContext()
    {
        var options = WindowOptions.Default;
        options.IsVisible = false;
        options.Size = new Vector2D<int>(16, 16);
        options.Title = "uwp-texture-tests";
        options.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible,
            new APIVersion(3, 3));
        IWindow window = Window.Create(options);
        window.Initialize();
        GL gl = GL.GetApi(window);
        return new Ctx(window, gl);
    }

    private static byte[] ReadRgba(GL gl, uint name, int width, int height)
    {
        gl.BindTexture(TextureTarget.Texture2D, name);
        byte[] buf = new byte[width * height * 4];
        gl.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.UnsignedByte, buf.AsSpan());
        return buf;
    }

    private static byte[] Texel(byte[] rgba, int x, int y, int width)
    {
        int o = (y * width + x) * 4;
        return new[] { rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3] };
    }

    [GlFact]
    public void Rgba32UploadReadsBackBottomFirstAndApplyReuploads()
    {
        RunWithGl(ctx =>
        {
            using var cache = new GlTextureCache(ctx.Gl);
            var tex = new UE.Texture2D(2, 2, UE.TextureFormat.RGBA32, false);
            tex.SetPixels(new[]
            {
                new UE.Color(1f, 0f, 0f, 1f), new UE.Color(0f, 1f, 0f, 1f),   // bottom row
                new UE.Color(0f, 0f, 1f, 1f), new UE.Color(1f, 1f, 1f, 0.5f), // top row
            });
            tex.wrapMode = UE.TextureWrapMode.Clamp;
            tex.filterMode = UE.FilterMode.Point;
            tex.Apply();

            uint name = cache.Get(tex);
            Assert.NotEqual(0u, name);
            byte[] rgba = ReadRgba(ctx.Gl, name, 2, 2);
            Assert.Equal(new byte[] { 255, 0, 0, 255 }, Texel(rgba, 0, 0, 2));
            Assert.Equal(new byte[] { 0, 255, 0, 255 }, Texel(rgba, 1, 0, 2));
            Assert.Equal(new byte[] { 0, 0, 255, 255 }, Texel(rgba, 0, 1, 2));
            Assert.Equal(new byte[] { 255, 255, 255, 128 }, Texel(rgba, 1, 1, 2));

            tex.SetPixel(0, 0, new UE.Color(0f, 0f, 0f, 1f));
            tex.Apply();
            Assert.Equal(name, cache.Get(tex));
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, Texel(ReadRgba(ctx.Gl, name, 2, 2), 0, 0, 2));
        });
    }

    [GlFact]
    public void NullAndUnsupportedTexturesMapToOneByOneWhite()
    {
        RunWithGl(ctx =>
        {
            using var cache = new GlTextureCache(ctx.Gl);
            uint white = cache.White;
            Assert.Equal(white, cache.Get(null));
            Assert.Equal(new byte[] { 255, 255, 255, 255 }, ReadRgba(ctx.Gl, white, 1, 1));

            var rt = new UE.RenderTexture(4, 4, 0);
            Assert.Equal(white, cache.Get(rt));
        });
    }

    [GlFact]
    public void Dxt1EndpointTexelsMatchInBothNativeAndCpuPaths()
    {
        RunWithGl(ctx =>
        {
            // Red / blue endpoints, row 0 indices 0 and 1 only. Endpoints are exact on any decoder.
            byte[] block = { 0x00, 0xF8, 0x1F, 0x00, 0x04, 0x00, 0x00, 0x00 };
            foreach (bool forceCpu in new[] { false, true })
            {
                var image = new TextureImage(4, 4, UnityTextureFormat.DXT1, 1,
                    UE.TextureWrapMode.Clamp, UE.FilterMode.Point, new[] { block });
                var source = new ShimTextureDataSource { RawProvider = _ => image };
                using var cacheWithSource = new GlTextureCache(ctx.Gl, source) { ForceCpuDecode = forceCpu };

                uint name = cacheWithSource.Get(new UE.Texture2D(4, 4, UE.TextureFormat.RGBA32, false));
                byte[] rgba = ReadRgba(ctx.Gl, name, 4, 4);
                Assert.Equal(new byte[] { 255, 0, 0, 255 }, Texel(rgba, 0, 0, 4));
                Assert.Equal(new byte[] { 0, 0, 255, 255 }, Texel(rgba, 1, 0, 4));
            }
        });
    }

    [GlFact]
    public void Dxt5MipChainUploadsEveryLevel()
    {
        RunWithGl(ctx =>
        {
            // 4x4 base + 2x2 mip, both one block. Base is opaque black, mip is opaque white (index 0 -> endpoint).
            byte[] baseBlock = new byte[16];
            baseBlock[0] = 255; // alpha0
            baseBlock[1] = 255; // alpha1 (both endpoints opaque)
            byte[] mip = new byte[16];
            mip[0] = 255;
            mip[1] = 255;
            mip[8] = 0xFF; mip[9] = 0xFF; // colour endpoints: white (RGB565 0xFFFF)
            var image = new TextureImage(4, 4, UnityTextureFormat.DXT5, 2,
                UE.TextureWrapMode.Clamp, UE.FilterMode.Trilinear, new[] { baseBlock, mip });

            using var cache = new GlTextureCache(ctx.Gl, new ShimTextureDataSource { RawProvider = _ => image });
            uint name = cache.Get(new UE.Texture2D(4, 4, UE.TextureFormat.RGBA32, false));

            ctx.Gl.BindTexture(TextureTarget.Texture2D, name);
            // GL_TEXTURE_MAX_LEVEL = 0x813D; the Silk enum member name is not stable across versions, so use the value.
            ctx.Gl.GetTexParameter(TextureTarget.Texture2D, (GetTextureParameter)0x813D, out int maxLevel);
            Assert.Equal(1, maxLevel);
            byte[] level1 = new byte[2 * 2 * 4];
            ctx.Gl.GetTexImage(TextureTarget.Texture2D, 1, PixelFormat.Rgba, PixelType.UnsignedByte, level1.AsSpan());
            Assert.Equal(new byte[] { 255, 255, 255, 255 }, Texel(level1, 0, 0, 2));
        });
    }
}
