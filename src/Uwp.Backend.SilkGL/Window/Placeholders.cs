#nullable enable

using GL = Silk.NET.OpenGL.GL;
using Texture = UnityEngine.Texture;
using System;
using System.Linq;
using Silk.NET.OpenGL;
using UnityEngine;

namespace Uwp.Backend.SilkGL.Window;

/// <summary>
/// Placeholder texture cache: every texture maps to one 1x1 white GL texture. Replaced by GlTextureCache.
/// </summary>
public sealed class WhiteTextureCache : IGlTextureCache
{
    private readonly GL _gl;
    private readonly uint _white;

    public WhiteTextureCache(GL gl)
    {
        _gl = gl ?? throw new ArgumentNullException(nameof(gl));
        _white = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _white);
        byte[] px = { 255, 255, 255, 255 };
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, 1, 1, 0,
            PixelFormat.Rgba, PixelType.UnsignedByte, px.AsSpan());
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        _gl.BindTexture(TextureTarget.Texture2D, 0);
    }

    public uint White => _white;

    public uint Get(Texture? texture) => _white;

    public void Invalidate(Texture texture)
    {
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_white);
    }
}

/// <summary>
/// Placeholder frame renderer: clears the default framebuffer to the background color of the enabled camera with
/// the lowest depth (Unity's first-drawn camera). With no camera it clears to black. Replaced by GlSceneRenderer.
/// </summary>
public sealed class ClearOnlyFrameRenderer : IGlFrameRenderer
{
    public void RenderFrame(GlContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        GL gl = ctx.Gl;
        Color clear = ResolveClearColor();

        gl.Viewport(0, 0, (uint)Math.Max(1, ctx.FramebufferWidth), (uint)Math.Max(1, ctx.FramebufferHeight));
        gl.ClearColor(clear.r, clear.g, clear.b, 1f); // opaque: Unity presents the frame without alpha blending
        gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
    }

    /// <summary>Background color used for the frame; exposed for tests.</summary>
    public static Color ResolveClearColor()
    {
        Camera? first = Camera.allCameras?
            .Where(c => c != null && c.enabled)
            .OrderBy(c => c.depth)
            .FirstOrDefault();
        return first is null ? Color.black : first.backgroundColor;
    }
}
