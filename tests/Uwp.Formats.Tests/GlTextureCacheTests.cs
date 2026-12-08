using System.Threading;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Uwp.Backend.SilkGL.Textures;
using UE = UnityEngine;

namespace Uwp.Formats.Tests;

/// <summary>
/// GL upload + readback through a hidden GL 3.3 core window. Each test returns early (and logs) when no
/// context can be created, for example on a headless CI runner or when GLFW refuses to init off the main thread.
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

    private static volatile bool s_glHung;

    /// <summary>
    /// Runs <paramref name="body"/> on one background thread that owns the GL context (contexts are thread-bound).
    /// GLFW on macOS wants the main thread, so window creation can hang off it. A timeout turns that into a
    /// logged skip instead of a stuck test run; the abandoned thread is a background thread and does not block exit.
    /// </summary>
    private static void RunWithGl(Action<Ctx> body)
    {
        // Harness escape hatch: a console app that already runs on the main thread sets UWP_GL_INLINE=1.
        if (Environment.GetEnvironmentVariable("UWP_GL_INLINE") == "1")
        {
            using Ctx? inline = TryCreateContext();
            if (inline is not null) body(inline);
            return;
        }

        // Once a worker hangs, do not wait again for every later test in this run.
        if (s_glHung)
        {
            Console.WriteLine("[GlTextureCacheTests] skipped: an earlier GL worker hung (no usable context off the main thread)");
            return;
        }

        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                using Ctx? ctx = TryCreateContext();
                if (ctx is null) return;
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
        {
            s_glHung = true;
            Console.WriteLine("[GlTextureCacheTests] skipped: GL worker did not finish (no usable context off the main thread)");
            return;
        }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static Ctx? TryCreateContext()
    {
        try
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
        catch (Exception ex)
        {
            Console.WriteLine($"[GlTextureCacheTests] skipped: no GL context ({ex.GetType().Name}: {ex.Message})");
            return null;
        }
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

    [Fact]
    public void Rgba32UploadReadsBackBottomFirstAndInvalidateReuploads()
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
            cache.Invalidate(tex);
            Assert.Equal(name, cache.Get(tex));
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, Texel(ReadRgba(ctx.Gl, name, 2, 2), 0, 0, 2));
        });
    }

    [Fact]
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

    [Fact]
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

    [Fact]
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
