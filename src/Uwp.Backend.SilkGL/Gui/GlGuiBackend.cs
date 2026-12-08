// GL implementation of the shim's IGuiBackend. IMGUI and GUIText/GUITexture calls record quads
// into a GuiBatch during the frame; EndFrame uploads one dynamic VBO and issues one draw per
// (texture, clip) run. Coordinates are top-left logical pixels (Unity IMGUI space); the projection
// maps Screen.width x Screen.height onto the framebuffer, so HiDPI scales without layout changes.
// All calls must happen on the window thread inside a frame.

using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using Uwp.Backend.SilkGL.Assets;
using UnityEngine;
using GL = Silk.NET.OpenGL.GL;
using Texture = UnityEngine.Texture;
using PrimitiveType = Silk.NET.OpenGL.PrimitiveType;

namespace Uwp.Backend.SilkGL.Gui
{
    internal sealed unsafe class GlGuiBackend : IGuiBackend, IDisposable
    {
        private readonly GL _gl;
        private readonly IGlTextureCache _textures;
        private readonly FontAtlasCache _fonts;
        private readonly GuiBatch _batch = new GuiBatch();
        private readonly Dictionary<(bool Bold, int Size), uint> _atlasTextures = new Dictionary<(bool, int), uint>();

        private uint _program;
        private uint _vao;
        private uint _vbo;
        private int _projectionLocation;
        private int _textureLocation;
        private bool _disposed;

        private int _framebufferWidth;
        private int _framebufferHeight;
        private float _logicalWidth = 1f;
        private float _logicalHeight = 1f;

        public GlGuiBackend(GL gl, IGlTextureCache textures)
            : this(gl, textures, new FontAtlasCache(DefaultAssets.RegularFontBytes, DefaultAssets.BoldFontBytes))
        {
        }

        internal GlGuiBackend(GL gl, IGlTextureCache textures, FontAtlasCache fonts)
        {
            _gl = gl ?? throw new ArgumentNullException(nameof(gl));
            _textures = textures ?? throw new ArgumentNullException(nameof(textures));
            _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
            CreatePipeline();
        }

        /// <summary>Number of quads recorded in the current frame.</summary>
        internal int QueuedVertexCount => _batch.VertexCount;

        /// <summary>Starts a frame. Logical size is Screen.width x Screen.height; framebuffer is the GL target.</summary>
        public void BeginFrame(int framebufferWidth, int framebufferHeight, float logicalWidth, float logicalHeight)
        {
            ThrowIfDisposed();
            _framebufferWidth = Math.Max(1, framebufferWidth);
            _framebufferHeight = Math.Max(1, framebufferHeight);
            _logicalWidth = logicalWidth > 0f ? logicalWidth : _framebufferWidth;
            _logicalHeight = logicalHeight > 0f ? logicalHeight : _framebufferHeight;
            _batch.Clear();
        }

        /// <summary>Sets the clip for subsequent draws (top-left logical pixels). Null removes it.</summary>
        internal void SetClip(PixelRect? clip)
        {
            _batch.Clip = clip;
        }

        /// <summary>Uploads and draws everything recorded since BeginFrame, then clears the batch.</summary>
        public void EndFrame()
        {
            ThrowIfDisposed();
            if (_batch.Commands.Count > 0) Flush();
            _batch.Clear();
        }

        public void FillRect(Rect rect, Color color, Texture texture)
        {
            uint tex = _textures.Get(texture);
            _batch.AddQuad(ToPixelRect(rect), GuiUv.Full, color, tex);
        }

        public void DrawTexture(Rect rect, Texture texture, Color tint)
        {
            uint tex = _textures.Get(texture);
            _batch.AddQuad(ToPixelRect(rect), GuiUv.Full, tint, tex);
        }

        public void DrawText(Rect rect, string text, Font font, int fontSize, FontStyle fontStyle,
                             TextAnchor anchor, Color color, bool wordWrap)
        {
            if (string.IsNullOrEmpty(text) || color.a <= 0f) return;

            FontAtlas atlas = _fonts.Get(fontStyle, fontSize);
            float hf = GuiTextLayout.HorizontalFactor(anchor);
            float vf = GuiTextLayout.VerticalFactor(anchor);
            TextLayoutResult layout = GuiTextLayout.Layout(atlas, text, wordWrap ? rect.width : 0f, hf);

            float originX = MathF.Round(rect.x + (rect.width - layout.Width) * hf);
            float originY = MathF.Round(rect.y + (rect.height - layout.Height) * vf);
            uint tex = GetAtlasTexture(atlas);
            float aw = atlas.Width, ah = atlas.Height;

            foreach (LaidOutGlyph g in layout.Glyphs)
            {
                GlyphMetrics m = atlas.Glyph(g.Codepoint);
                float w = m.X1 - m.X0, h = m.Y1 - m.Y0;
                if (!(w > 0f) || !(h > 0f)) continue;
                PixelRect dst = new PixelRect(
                    MathF.Round(originX + g.X + m.XOff),
                    MathF.Round(originY + g.BaselineY + m.YOff),
                    w, h);
                // Atlas row 0 is the top row, so top edges sample the small v values.
                GuiUv uv = new GuiUv(m.X0 / aw, m.Y0 / ah, m.X1 / aw, m.Y1 / ah);
                _batch.AddQuad(dst, uv, color, tex);
            }
        }

        public Vector2 MeasureText(string text, Font font, int fontSize, FontStyle fontStyle)
        {
            if (string.IsNullOrEmpty(text)) return new Vector2(0f, 0f);
            FontAtlas atlas = _fonts.Get(fontStyle, fontSize);
            (float w, float h) = GuiTextLayout.Measure(atlas, text);
            return new Vector2(w, h);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (uint tex in _atlasTextures.Values) _gl.DeleteTexture(tex);
            _atlasTextures.Clear();
            if (_vbo != 0) _gl.DeleteBuffer(_vbo);
            if (_vao != 0) _gl.DeleteVertexArray(_vao);
            if (_program != 0) _gl.DeleteProgram(_program);
            _vbo = _vao = _program = 0;
        }

        private static PixelRect ToPixelRect(Rect r) => new PixelRect(r.x, r.y, r.width, r.height);

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(GlGuiBackend));
        }

        private uint GetAtlasTexture(FontAtlas atlas)
        {
            var key = (atlas.Bold, atlas.PixelSize);
            if (_atlasTextures.TryGetValue(key, out uint existing)) return existing;

            byte[] rgba = atlas.CreateRgba();
            uint tex = _gl.GenTexture();
            _gl.BindTexture(TextureTarget.Texture2D, tex);
            fixed (byte* p = rgba)
            {
                _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8,
                               (uint)atlas.Width, (uint)atlas.Height, 0,
                               PixelFormat.Rgba, PixelType.UnsignedByte, p);
            }
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
            _gl.BindTexture(TextureTarget.Texture2D, 0);

            _atlasTextures[key] = tex;
            return tex;
        }

        private void CreatePipeline()
        {
            uint vs = CompileShader(ShaderType.VertexShader, GuiShaders.Vertex);
            uint fs = CompileShader(ShaderType.FragmentShader, GuiShaders.Fragment);
            _program = _gl.CreateProgram();
            _gl.AttachShader(_program, vs);
            _gl.AttachShader(_program, fs);
            _gl.LinkProgram(_program);
            _gl.GetProgram(_program, GLEnum.LinkStatus, out int linked);
            string? log = linked == 0 ? _gl.GetProgramInfoLog(_program) : null;
            _gl.DetachShader(_program, vs);
            _gl.DetachShader(_program, fs);
            _gl.DeleteShader(vs);
            _gl.DeleteShader(fs);
            if (linked == 0) throw new InvalidOperationException("GUI shader link failed: " + log);

            _projectionLocation = _gl.GetUniformLocation(_program, "uProjection");
            _textureLocation = _gl.GetUniformLocation(_program, "uTexture");

            _vao = _gl.GenVertexArray();
            _vbo = _gl.GenBuffer();
            _gl.BindVertexArray(_vao);
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
            int stride = GuiBatch.FloatsPerVertex * sizeof(float);
            _gl.EnableVertexAttribArray(0);
            _gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, (uint)stride, (void*)0);
            _gl.EnableVertexAttribArray(1);
            _gl.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, (uint)stride, (void*)(2 * sizeof(float)));
            _gl.EnableVertexAttribArray(2);
            _gl.VertexAttribPointer(2, 4, VertexAttribPointerType.Float, false, (uint)stride, (void*)(4 * sizeof(float)));
            _gl.BindVertexArray(0);
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
        }

        private uint CompileShader(ShaderType type, string source)
        {
            uint shader = _gl.CreateShader(type);
            _gl.ShaderSource(shader, source);
            _gl.CompileShader(shader);
            _gl.GetShader(shader, ShaderParameterName.CompileStatus, out int ok);
            if (ok == 0)
            {
                string log = _gl.GetShaderInfoLog(shader);
                _gl.DeleteShader(shader);
                throw new InvalidOperationException($"GUI {type} compile failed: {log}");
            }
            return shader;
        }

        private void Flush()
        {
            float[] vertices = _batch.ToVertexArray();
            float sx = _framebufferWidth / _logicalWidth;
            float sy = _framebufferHeight / _logicalHeight;

            // Save only what this pass changes.
            bool blend = _gl.IsEnabled(EnableCap.Blend);
            bool depth = _gl.IsEnabled(EnableCap.DepthTest);
            bool cull = _gl.IsEnabled(EnableCap.CullFace);
            bool scissor = _gl.IsEnabled(EnableCap.ScissorTest);
            Span<int> previousViewport = stackalloc int[4];
            _gl.GetInteger(GetPName.Viewport, previousViewport);

            _gl.Enable(EnableCap.Blend);
            _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            _gl.Disable(EnableCap.DepthTest);
            _gl.Disable(EnableCap.CullFace);
            _gl.Viewport(0, 0, (uint)_framebufferWidth, (uint)_framebufferHeight);

            float[] projection =
            {
                2f / _logicalWidth, 0f, 0f, 0f,
                0f, -2f / _logicalHeight, 0f, 0f,
                0f, 0f, -1f, 0f,
                -1f, 1f, 0f, 1f,
            };

            _gl.UseProgram(_program);
            fixed (float* pm = projection) _gl.UniformMatrix4(_projectionLocation, 1, false, pm);
            _gl.Uniform1(_textureLocation, 0);
            _gl.ActiveTexture(TextureUnit.Texture0);

            _gl.BindVertexArray(_vao);
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
            fixed (float* pv = vertices)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertices.Length * sizeof(float)), pv, BufferUsageARB.StreamDraw);

            foreach (GuiDrawCommand cmd in _batch.Commands)
            {
                if (cmd.Clip is PixelRect clip)
                {
                    // GL scissor is bottom-left and in framebuffer pixels.
                    int x = (int)MathF.Floor(clip.X * sx);
                    int y = (int)MathF.Floor(_framebufferHeight - (clip.Y + clip.Height) * sy);
                    int w = (int)MathF.Ceiling(clip.Width * sx);
                    int h = (int)MathF.Ceiling(clip.Height * sy);
                    _gl.Enable(EnableCap.ScissorTest);
                    _gl.Scissor(x, y, (uint)Math.Max(0, w), (uint)Math.Max(0, h));
                }
                else
                {
                    _gl.Disable(EnableCap.ScissorTest);
                }
                _gl.BindTexture(TextureTarget.Texture2D, cmd.Texture);
                _gl.DrawArrays(PrimitiveType.Triangles, cmd.FirstVertex, (uint)cmd.VertexCount);
            }

            _gl.BindTexture(TextureTarget.Texture2D, 0);
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
            _gl.BindVertexArray(0);
            _gl.UseProgram(0);

            _gl.Viewport(previousViewport[0], previousViewport[1], (uint)previousViewport[2], (uint)previousViewport[3]);
            SetFlag(EnableCap.Blend, blend);
            SetFlag(EnableCap.DepthTest, depth);
            SetFlag(EnableCap.CullFace, cull);
            SetFlag(EnableCap.ScissorTest, scissor);
        }

        private void SetFlag(EnableCap cap, bool on)
        {
            if (on) _gl.Enable(cap);
            else _gl.Disable(cap);
        }
    }
}
