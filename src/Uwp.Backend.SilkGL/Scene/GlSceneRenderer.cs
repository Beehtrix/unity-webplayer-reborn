#nullable enable

using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using UnityEngine;
using GL = Silk.NET.OpenGL.GL;
using PrimitiveType = Silk.NET.OpenGL.PrimitiveType;
using Shader = UnityEngine.Shader;
using Texture = UnityEngine.Texture;
using UnityEngine.Internal;

namespace Uwp.Backend.SilkGL;

/// <summary>
/// 3D scene pass. Implements the shim's IRenderBackend for camera rendering and draws MeshRenderers
/// with the Tier-1 built-in GLSL programs. Must be used on the window thread with the GL context current.
/// Blit, GL immediate mode, gizmos and ReadPixels are not implemented here (no-ops).
/// </summary>
public sealed class GlSceneRenderer : IRenderBackend, IDisposable
{
    /// <summary>Ambient term used for lit materials (the shim has no RenderSettings yet).</summary>
    public static readonly Vector3 DefaultAmbient = new Vector3(0.2f, 0.2f, 0.2f);

    public const int MaxLights = 4;

    private GL? _gl;
    private GlProgram?[]? _programs;
    private GlMeshCache? _meshes;

    /// <summary>Context used by RenderCamera when the game calls Camera.Render(). Set by GlFrameRenderer each frame.</summary>
    public GlContext? Context { get; set; }

    public GlSceneRenderer()
    {
    }

    public GlSceneRenderer(GlContext context)
    {
        Context = context;
    }

    // ---- IRenderBackend ----

    /// <summary>Called by Camera.Render(). Draws the camera into the currently bound framebuffer.</summary>
    public void RenderCamera(Camera camera, Shader replacementShader, string replacementTag)
    {
        GlContext? ctx = Context;
        if (ctx == null || camera == null) return;
        DrawCamera(ctx, camera);
    }

    public void Blit(Texture source, RenderTexture destination, Material material, int pass)
    {
        // Full-screen blits belong to the texture/post path; not part of the 3D scene pass yet.
    }

    public void BlitMultiTap(Texture source, RenderTexture destination, Material material, Vector2[] offsets)
    {
    }

    public void TextureChanged(Texture texture)
    {
        if (texture == null) return;
        Context?.Textures.Invalidate(texture);
    }

    public void ReadPixels(Texture2D target, Rect source, int destX, int destY)
    {
    }

    public void GLImmediate(int mode, Vector3[] vertices, Vector2[] texCoords, bool revertBackfacing)
    {
    }

    public void GizmoLine(Vector3 from, Vector3 to, Color color)
    {
    }

    public bool SetPass(Material material, int pass)
    {
        return material != null;
    }

    // ---- scene drawing ----

    /// <summary>Renders one camera into its pixelRect with clear flags, then opaque and transparent meshes.</summary>
    public void DrawCamera(GlContext ctx, Camera camera)
    {
        if (camera == null) return;
        // Render-texture targets are not supported in M3; those cameras are skipped so they cannot paint the window.
        if (camera.targetTexture != null) return;

        GL gl = ctx.Gl;
        EnsureResources(gl);

        Rect pr = camera.pixelRect;
        double sx = Screen.width > 0 ? ctx.FramebufferWidth / (double)Screen.width : 1.0;
        double sy = Screen.height > 0 ? ctx.FramebufferHeight / (double)Screen.height : 1.0;
        int x = (int)Math.Round(pr.x * sx);
        int y = (int)Math.Round(pr.y * sy);
        int w = (int)Math.Round(pr.width * sx);
        int h = (int)Math.Round(pr.height * sy);
        if (w <= 0 || h <= 0) return;

        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(x, y, (uint)w, (uint)h);
        gl.Viewport(x, y, (uint)w, (uint)h);
        gl.DepthMask(true);
        gl.ColorMask(true, true, true, true);
        ClearFor(gl, camera);
        gl.Disable(EnableCap.ScissorTest);

        float[] viewProj = SceneMath.ViewProjection(camera);
        Vector3 camPos = camera.transform.position;
        List<DrawItem> opaque = new List<DrawItem>();
        List<DrawItem> transparent = new List<DrawItem>();
        CollectLights(out float[] lightPos, out float[] lightColor, out int lightCount);
        CollectDraws(ctx, camera, camPos, opaque, transparent);

        float[] ambient = { DefaultAmbient.x, DefaultAmbient.y, DefaultAmbient.z };
        List<DrawItem> sortedOpaque = SceneSorting.SortOpaque(opaque, d => d.Distance);
        List<DrawItem> sortedTransparent = SceneSorting.SortTransparent(transparent, d => d.Distance);

        gl.Enable(EnableCap.DepthTest);
        gl.DepthFunc(DepthFunction.Lequal);
        gl.Disable(EnableCap.Blend);
        gl.DepthMask(true);
        foreach (DrawItem item in sortedOpaque)
            Draw(ctx, item, viewProj, ambient, lightPos, lightColor, lightCount, camPos);

        foreach (DrawItem item in sortedTransparent)
        {
            ApplyBlend(gl, item.Info.Blend);
            Draw(ctx, item, viewProj, ambient, lightPos, lightColor, lightCount, camPos);
        }

        gl.Disable(EnableCap.Blend);
        gl.DepthMask(true);
        gl.BindVertexArray(0);
        gl.UseProgram(0);
    }

    /// <summary>Releases GL objects. Call on the window thread while the context is current.</summary>
    public void Dispose()
    {
        if (_programs != null)
        {
            foreach (GlProgram? p in _programs) p?.Dispose();
            _programs = null;
        }
        _meshes?.Dispose();
        _meshes = null;
        _gl = null;
    }

    private void EnsureResources(GL gl)
    {
        if (_gl == gl && _programs != null && _meshes != null) return;
        Dispose();
        _gl = gl;
        _programs = new GlProgram?[3];
        _programs[(int)SceneShaderKind.Lit] = new GlProgram(gl, GlShaderSources.Vertex, GlShaderSources.LitFragment);
        _programs[(int)SceneShaderKind.Unlit] = new GlProgram(gl, GlShaderSources.Vertex, GlShaderSources.UnlitFragment);
        _programs[(int)SceneShaderKind.Particle] = new GlProgram(gl, GlShaderSources.Vertex, GlShaderSources.ParticleFragment);
        _meshes = new GlMeshCache(gl);
    }

    private static void ClearFor(GL gl, Camera camera)
    {
        switch (camera.clearFlags)
        {
            case CameraClearFlags.Skybox:
            case CameraClearFlags.SolidColor:
                Color bg = camera.backgroundColor;
                gl.ClearColor(bg.r, bg.g, bg.b, bg.a);
                gl.ClearDepth(1.0);
                gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
                break;
            case CameraClearFlags.Depth:
                gl.ClearDepth(1.0);
                gl.Clear((uint)ClearBufferMask.DepthBufferBit);
                break;
            case CameraClearFlags.Nothing:
                break;
        }
    }

    private static void ApplyBlend(GL gl, SceneBlendMode mode)
    {
        switch (mode)
        {
            case SceneBlendMode.Alpha:
                gl.Enable(EnableCap.Blend);
                gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
                gl.DepthMask(false);
                break;
            case SceneBlendMode.Additive:
                gl.Enable(EnableCap.Blend);
                gl.BlendFunc(BlendingFactor.One, BlendingFactor.One);
                gl.DepthMask(false);
                break;
            default:
                gl.Disable(EnableCap.Blend);
                gl.DepthMask(true);
                break;
        }
    }

    private static bool LayerIncluded(Camera camera, GameObject go)
    {
        int layer = go.layer;
        if (layer < 0 || layer > 31) return false;
        return ((camera.cullingMask >> layer) & 1) != 0;
    }

    private void CollectDraws(GlContext ctx, Camera camera, Vector3 camPos,
                              List<DrawItem> opaque, List<DrawItem> transparent)
    {
        foreach (MeshRenderer renderer in ObjectRegistry.OfType<MeshRenderer>())
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (!LayerIncluded(camera, renderer.gameObject)) continue;
            MeshFilter filter = renderer.gameObject.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            AddRenderer(ctx, renderer, filter.sharedMesh, camPos, opaque, transparent);
        }

        foreach (SkinnedMeshRenderer renderer in ObjectRegistry.OfType<SkinnedMeshRenderer>())
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (!LayerIncluded(camera, renderer.gameObject)) continue;
            if (renderer.sharedMesh == null) continue;
            // Rest-pose draw: no skinning in M3.
            AddRenderer(ctx, renderer, renderer.sharedMesh, camPos, opaque, transparent);
        }
    }

    private void AddRenderer(GlContext ctx, Renderer renderer, Mesh mesh, Vector3 camPos,
                             List<DrawItem> opaque, List<DrawItem> transparent)
    {
        GpuMesh gpu = _meshes!.Get(mesh);
        Material[] mats = renderer.sharedMaterials ?? new Material[0];
        float[] model = SceneMath.FromShim(renderer.transform.localToWorldMatrix);
        float[] normal = SceneMath.NormalMatrix3(model);
        Vector3 p = renderer.transform.position;
        float dx = p.x - camPos.x, dy = p.y - camPos.y, dz = p.z - camPos.z;
        float dist = dx * dx + dy * dy + dz * dz;

        int subCount = Math.Min(gpu.Submeshes.Length, Math.Max(1, mesh.subMeshCount));
        for (int s = 0; s < subCount; s++)
        {
            if (gpu.Submeshes[s].IndexCount == 0) continue;
            Material? mat = mats.Length == 0 ? null : mats[Math.Min(s, mats.Length - 1)];
            SceneShaderInfo info = mat == null
                ? SceneShaderMap.Classify(null, 2000)
                : SceneShaderMap.Classify(mat.shader == null ? null : mat.shader.shaderName, mat.renderQueue);
            DrawItem item = new DrawItem(gpu.Submeshes[s], mat, info, model, normal, dist);
            if (info.IsTransparent) transparent.Add(item);
            else opaque.Add(item);
        }
    }

    private static void CollectLights(out float[] lightPos, out float[] lightColor, out int count)
    {
        lightPos = new float[MaxLights * 4];
        lightColor = new float[MaxLights * 4];
        count = 0;
        foreach (Light light in ObjectRegistry.OfType<Light>())
        {
            if (count >= MaxLights) break;
            if (!light.enabled || !light.gameObject.activeInHierarchy) continue;
            if (light.type != LightType.Directional && light.type != LightType.Point && light.type != LightType.Spot) continue;
            Color c = light.color;
            float intensity = light.intensity;
            int o = count * 4;
            if (light.type == LightType.Directional)
            {
                // Lights shine along transform.forward; the shader wants the direction toward the light.
                Vector3 toLight = -light.transform.forward;
                lightPos[o] = toLight.x;
                lightPos[o + 1] = toLight.y;
                lightPos[o + 2] = toLight.z;
                lightPos[o + 3] = 0f;
            }
            else
            {
                Vector3 pos = light.transform.position;
                lightPos[o] = pos.x;
                lightPos[o + 1] = pos.y;
                lightPos[o + 2] = pos.z;
                lightPos[o + 3] = 1f;
            }
            lightColor[o] = c.r * intensity;
            lightColor[o + 1] = c.g * intensity;
            lightColor[o + 2] = c.b * intensity;
            lightColor[o + 3] = light.range > 0f ? light.range : 10f;
            count++;
        }
    }

    private void Draw(GlContext ctx, DrawItem item, float[] viewProj, float[] ambient,
                      float[] lightPos, float[] lightColor, int lightCount, Vector3 camPos)
    {
        GL gl = ctx.Gl;
        GlProgram program = _programs![(int)item.Info.Kind]!;
        program.Use();

        program.SetMat4RowMajor("uViewProj", viewProj);
        program.SetMat4RowMajor("uModel", item.Model);
        program.SetMat3RowMajor("uNormalMatrix", item.Normal);
        program.SetVec3("uAmbient", ambient[0], ambient[1], ambient[2]);
        program.SetInt("uLightCount", lightCount);
        program.SetVec4Array("uLightPos", lightPos);
        program.SetVec4Array("uLightColor", lightColor);

        Material? mat = item.Material;
        Color tint = mat != null ? mat.color : new Color(1f, 1f, 1f, 1f);
        Vector2 scale = mat != null ? mat.mainTextureScale : new Vector2(1f, 1f);
        Vector2 offset = mat != null ? mat.mainTextureOffset : new Vector2(0f, 0f);
        program.SetVec4("uMainST", scale.x, scale.y, offset.x, offset.y);
        program.SetVec4("uColor", tint.r, tint.g, tint.b, tint.a);
        float cutoff = -1f;
        if (item.Info.AlphaTest)
            cutoff = mat != null && mat.HasProperty("_Cutoff") ? mat.GetFloat("_Cutoff") : 0.5f;
        program.SetFloat("uCutoff", cutoff);
        program.SetFloat("uEmissive", item.Info.Emissive ? 0.5f : 0f);
        program.SetInt("uMainTex", 0);

        uint tex = ctx.Textures.Get(mat != null ? mat.mainTexture : null);
        gl.ActiveTexture(TextureUnit.Texture0);
        gl.BindTexture(TextureTarget.Texture2D, tex);

        gl.BindVertexArray(item.Submesh.Vao);
        unsafe
        {
            gl.DrawElements(PrimitiveType.Triangles, (uint)item.Submesh.IndexCount, DrawElementsType.UnsignedInt, (void*)0);
        }
        gl.BindVertexArray(0);
    }

    private readonly struct DrawItem
    {
        public DrawItem(GpuSubmesh submesh, Material? material, SceneShaderInfo info, float[] model, float[] normal, float distance)
        {
            Submesh = submesh;
            Material = material;
            Info = info;
            Model = model;
            Normal = normal;
            Distance = distance;
        }

        public GpuSubmesh Submesh { get; }
        public Material? Material { get; }
        public SceneShaderInfo Info { get; }
        public float[] Model { get; }
        public float[] Normal { get; }
        public float Distance { get; }
    }
}
