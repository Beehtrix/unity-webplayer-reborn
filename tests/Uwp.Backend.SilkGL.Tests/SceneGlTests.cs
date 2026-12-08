using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.Core.Contexts;
using Silk.NET.OpenGL;
using UnityEngine;
using Xunit;
using GL = Silk.NET.OpenGL.GL;
using Shader = UnityEngine.Shader;

namespace Uwp.Backend.SilkGL.Tests
{
    /// <summary>
    /// Offscreen GL 3.3 core render of a cube. Skips (passes with a console note) when no GL 3.3 core
    /// context can be created, e.g. headless CI.
    /// </summary>
    public class SceneGlTests
    {
        private const int Size = 128;

        [Fact]
        public void Cube_RendersNonBackgroundPixelAtCenter()
        {
            using OffscreenGl gl = OffscreenGl.TryCreate(Size, out string reason);
            if (gl == null)
            {
                Console.WriteLine("SKIP Cube_RendersNonBackgroundPixelAtCenter: " + reason);
                return;
            }

            GL api = gl.Gl;
            using WhiteTextures textures = new WhiteTextures(api);
            GlContext ctx = new GlContext(api, textures) { FramebufferWidth = Size, FramebufferHeight = Size };

            Color clear = new Color(1f, 0f, 0f, 1f);
            GameObject camGo = new GameObject("scene-test-camera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 0f, -5f);
            cam.transform.rotation = Quaternion.identity;
            cam.aspect = 1f;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = clear;

            // Directional light shining along +Z, i.e. toward the camera's side of the cube.
            GameObject lightGo = new GameObject("scene-test-light");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 1f, 1f, 1f);
            light.intensity = 1f;
            light.transform.rotation = Quaternion.identity;

            GameObject cubeGo = new GameObject("scene-test-cube");
            MeshFilter filter = cubeGo.AddComponent<MeshFilter>();
            filter.sharedMesh = MakeCube(1f);
            MeshRenderer renderer = cubeGo.AddComponent<MeshRenderer>();
            Material mat = new Material(Shader.Find("Diffuse"));
            mat.color = new Color(0.2f, 0.9f, 0.3f, 1f);
            renderer.sharedMaterial = mat;

            using GlSceneRenderer scene = new GlSceneRenderer();
            scene.DrawCamera(ctx, cam);
            api.Finish();

            byte[] pixels = ReadCenter(api, Size);
            bool differs = Math.Abs(pixels[0] - 255) > 8 || pixels[1] > 8 || pixels[2] > 8;
            Assert.True(differs, $"center pixel {pixels[0]},{pixels[1]},{pixels[2]} equals clear color");
            // The lit green face should have a visible green channel.
            Assert.True(pixels[1] > 40, $"expected lit green, got {pixels[0]},{pixels[1]},{pixels[2]}");
        }

        [Fact]
        public void Camera_ClearFlagsNothing_LeavesPreviousContents()
        {
            using OffscreenGl gl = OffscreenGl.TryCreate(Size, out string reason);
            if (gl == null)
            {
                Console.WriteLine("SKIP Camera_ClearFlagsNothing_LeavesPreviousContents: " + reason);
                return;
            }

            GL api = gl.Gl;
            using WhiteTextures textures = new WhiteTextures(api);
            GlContext ctx = new GlContext(api, textures) { FramebufferWidth = Size, FramebufferHeight = Size };
            api.ClearColor(0f, 0f, 1f, 1f);
            api.Clear((uint)ClearBufferMask.ColorBufferBit);

            GameObject camGo = new GameObject("nothing-camera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 0f, -5f);
            cam.aspect = 1f;
            cam.clearFlags = CameraClearFlags.Nothing;

            using GlSceneRenderer scene = new GlSceneRenderer();
            scene.DrawCamera(ctx, cam);
            api.Finish();

            byte[] pixels = ReadCenter(api, Size);
            Assert.True(pixels[2] > 240, "blue from the previous contents should survive a Nothing clear");
        }

        private static byte[] ReadCenter(GL gl, int size)
        {
            byte[] all = new byte[size * size * 4];
            gl.ReadPixels(0, 0, (uint)size, (uint)size, PixelFormat.Rgba, PixelType.UnsignedByte, all.AsSpan());
            int o = ((size / 2) * size + size / 2) * 4;
            return new[] { all[o], all[o + 1], all[o + 2] };
        }

        /// <summary>Unit cube with 8 shared corners; smooth normals are computed by the mesh cache.</summary>
        private static Mesh MakeCube(float h)
        {
            Mesh mesh = new Mesh();
            mesh.vertices = new[]
            {
                new Vector3(-h, -h, -h), new Vector3(h, -h, -h), new Vector3(h, h, -h), new Vector3(-h, h, -h),
                new Vector3(-h, -h, h), new Vector3(h, -h, h), new Vector3(h, h, h), new Vector3(-h, h, h),
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 4, 7, 0, 7, 3,
                1, 2, 6, 1, 6, 5,
                3, 7, 6, 3, 6, 2,
                0, 1, 5, 0, 5, 4,
            };
            return mesh;
        }

        private sealed class WhiteTextures : IGlTextureCache
        {
            private readonly GL _gl;
            private readonly uint _white;

            public WhiteTextures(GL gl)
            {
                _gl = gl;
                _white = _gl.GenTexture();
                _gl.BindTexture(TextureTarget.Texture2D, _white);
                byte[] px = { 255, 255, 255, 255 };
                _gl.TexImage2D<byte>(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, 1, 1, 0,
                                     PixelFormat.Rgba, PixelType.UnsignedByte, px);
                _gl.BindTexture(TextureTarget.Texture2D, 0);
            }

            public uint White => _white;

            public uint Get(UnityEngine.Texture texture) => _white;

            public void Invalidate(UnityEngine.Texture texture)
            {
            }

            public void Dispose()
            {
                _gl.DeleteTexture(_white);
            }
        }

        /// <summary>
        /// Offscreen GL 4.1 core context (GLSL 330 is a subset) via CGL, with a color+depth FBO as the target.
        /// CGL contexts need no window and work on any thread, unlike GLFW which must create windows on the main thread.
        /// Returns null (with a reason) on non-macOS hosts or when no context can be created.
        /// </summary>
        private sealed class OffscreenGl : IDisposable
        {
            private const string Framework = "/System/Library/Frameworks/OpenGL.framework/OpenGL";
            private const int kCGLPFAAccelerated = 73;
            private const int kCGLPFAOpenGLProfile = 99;
            private const int kCGLOGLPVersion_GL4_Core = 0x4100;
            private const int kCGLPFAColorSize = 8;
            private const int kCGLPFADepthSize = 12;

            [DllImport(Framework)] private static extern int CGLChoosePixelFormat(int[] attribs, out IntPtr pix, out int npix);
            [DllImport(Framework)] private static extern int CGLCreateContext(IntPtr pix, IntPtr share, out IntPtr ctx);
            [DllImport(Framework)] private static extern int CGLSetCurrentContext(IntPtr ctx);
            [DllImport(Framework)] private static extern int CGLDestroyContext(IntPtr ctx);
            [DllImport(Framework)] private static extern int CGLDestroyPixelFormat(IntPtr pix);

            private readonly IntPtr _context;
            private readonly uint _fbo;
            private readonly uint _color;
            private readonly uint _depth;

            private OffscreenGl(IntPtr context, GL gl, int size)
            {
                _context = context;
                Gl = gl;
                _color = gl.GenTexture();
                gl.BindTexture(TextureTarget.Texture2D, _color);
                gl.TexImage2D<byte>(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, (uint)size, (uint)size, 0,
                                    PixelFormat.Rgba, PixelType.UnsignedByte, ReadOnlySpan<byte>.Empty);
                gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
                gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);

                _depth = gl.GenRenderbuffer();
                gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depth);
                gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)size, (uint)size);

                _fbo = gl.GenFramebuffer();
                gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
                gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
                                        TextureTarget.Texture2D, _color, 0);
                gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment,
                                           RenderbufferTarget.Renderbuffer, _depth);
                gl.Viewport(0, 0, (uint)size, (uint)size);
            }

            public GL Gl { get; }

            public static OffscreenGl TryCreate(int size, out string reason)
            {
                reason = null;
                if (!OperatingSystem.IsMacOS())
                {
                    reason = "offscreen GL test is implemented for macOS CGL only";
                    return null;
                }
                try
                {
                    int[] attribs =
                    {
                        kCGLPFAAccelerated,
                        kCGLPFAOpenGLProfile, kCGLOGLPVersion_GL4_Core,
                        kCGLPFAColorSize, 24,
                        kCGLPFADepthSize, 24,
                        0,
                    };
                    if (CGLChoosePixelFormat(attribs, out IntPtr pix, out int npix) != 0 || pix == IntPtr.Zero || npix == 0)
                    {
                        reason = "CGLChoosePixelFormat failed (no GL 4.1 core renderer)";
                        return null;
                    }
                    int err = CGLCreateContext(pix, IntPtr.Zero, out IntPtr ctx);
                    CGLDestroyPixelFormat(pix);
                    if (err != 0 || ctx == IntPtr.Zero)
                    {
                        reason = "CGLCreateContext failed, error " + err;
                        return null;
                    }
                    if (CGLSetCurrentContext(ctx) != 0)
                    {
                        CGLDestroyContext(ctx);
                        reason = "CGLSetCurrentContext failed";
                        return null;
                    }
                    IntPtr lib = NativeLibrary.Load(Framework);
                    GL gl = GL.GetApi(new LamdaNativeContext(name =>
                    {
                        return NativeLibrary.TryGetExport(lib, name, out IntPtr proc) ? proc : IntPtr.Zero;
                    }));
                    return new OffscreenGl(ctx, gl, size);
                }
                catch (Exception ex)
                {
                    reason = "no GL context (" + ex.GetType().Name + ": " + ex.Message + ")";
                    return null;
                }
            }

            public void Dispose()
            {
                Gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
                Gl.DeleteFramebuffer(_fbo);
                Gl.DeleteRenderbuffer(_depth);
                Gl.DeleteTexture(_color);
                CGLSetCurrentContext(IntPtr.Zero);
                CGLDestroyContext(_context);
            }
        }
    }
}
