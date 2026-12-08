#nullable enable

using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using UnityEngine;
using GL = Silk.NET.OpenGL.GL;
using Texture = UnityEngine.Texture;

namespace Uwp.Backend.SilkGL;

/// <summary>
/// Per-frame entry point: renders every enabled camera in depth order through a GlSceneRenderer,
/// then runs the optional GUI overlay callback (the GUI agent plugs IMGUI/GUITexture drawing in here).
/// </summary>
public sealed class GlFrameRenderer : IGlFrameRenderer
{
    private readonly GlSceneRenderer _scene;

    public GlFrameRenderer(GlSceneRenderer scene, Action<GlContext>? guiOverlay = null)
    {
        _scene = scene ?? throw new ArgumentNullException(nameof(scene));
        GuiOverlay = guiOverlay;
    }

    /// <summary>Runs after all cameras, with the full framebuffer viewport. Null disables the overlay.</summary>
    public Action<GlContext>? GuiOverlay { get; set; }

    public void RenderFrame(GlContext ctx)
    {
        GL gl = ctx.Gl;
        _scene.Context = ctx;
        gl.Disable(EnableCap.ScissorTest);
        gl.Disable(EnableCap.Blend);
        gl.DepthMask(true);

        int rendered = 0;
        foreach (Camera camera in SceneSorting.SortCameras(Camera.allCameras))
        {
            _scene.DrawCamera(ctx, camera);
            rendered++;
        }

        if (rendered == 0)
        {
            // No camera: Unity leaves the window cleared; clear so a stale frame is not shown.
            gl.Viewport(0, 0, (uint)Math.Max(1, ctx.FramebufferWidth), (uint)Math.Max(1, ctx.FramebufferHeight));
            gl.ClearColor(0f, 0f, 0f, 1f);
            gl.DepthMask(true);
            gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
        }

        gl.Viewport(0, 0, (uint)Math.Max(1, ctx.FramebufferWidth), (uint)Math.Max(1, ctx.FramebufferHeight));
        gl.Disable(EnableCap.DepthTest);
        gl.Disable(EnableCap.Blend);
        gl.DepthMask(true);
        GuiOverlay?.Invoke(ctx);
    }
}
