#nullable enable

using Silk.NET.OpenGL;

namespace Uwp.Backend.SilkGL;

/*
 * PINNED M3 CONTRACT shared by the parallel M3 work areas. Do not change signatures without
 * updating every owner.
 *
 *   Window/   (owner: window+input agent)  GlWindowHost: creates the Silk.NET window + GL 3.3 core context
 *             (macOS: forward-compatible 3.3 core), owns the frame loop, drives PlayerLoop.Step(), feeds
 *             input into UnityEngine.Input via its IInputSource, sets Screen size, and calls
 *             IGlFrameRenderer.RenderFrame each frame. Also offscreen mode (hidden window + FBO readback)
 *             for tests and `uwp screenshot`.
 *   Textures/ (owner: texture agent)       GlTextureCache : IGlTextureCache.
 *   Gui/      (owner: GUI agent)           GlGuiBackend : UnityEngine.Internal IGuiBackend, font atlas, fallback assets.
 *   Scene/    (owner: 3D agent)            GlSceneRenderer : UnityEngine IRenderBackend (RenderCamera etc.),
 *             Tier-1 GLSL 330 shaders, mesh upload cache.
 *
 * All GL calls happen on the window thread, inside RenderFrame.
 */

/// <summary>Shared GL state passed to every renderer component.</summary>
public sealed class GlContext
{
    public GlContext(GL gl, IGlTextureCache textures)
    {
        Gl = gl;
        Textures = textures;
    }

    public GL Gl { get; }
    public IGlTextureCache Textures { get; }

    /// <summary>Framebuffer size in pixels (may differ from window size on HiDPI).</summary>
    public int FramebufferWidth { get; set; }
    public int FramebufferHeight { get; set; }
}

/// <summary>Uploads shim textures to GL on demand and tracks changes (Texture2D.Apply -> TextureChanged).</summary>
public interface IGlTextureCache : System.IDisposable
{
    /// <summary>GL texture name for a shim texture (uploads/decodes lazily); a 1x1 white texture for null/unsupported.</summary>
    uint Get(UnityEngine.Texture? texture);

    /// <summary>Marks a texture dirty so the next Get re-uploads it.</summary>
    void Invalidate(UnityEngine.Texture texture);

    uint White { get; }
}

/// <summary>Per-frame rendering entry point the window host calls after PlayerLoop.Step().</summary>
public interface IGlFrameRenderer
{
    /// <summary>Renders all enabled cameras by depth (3D), then GUITexture/GUIText elements and the OnGUI pass.</summary>
    void RenderFrame(GlContext ctx);
}
