// The 2D frame pass: GUITexture/GUIText elements first (Unity GUILayer order), then the IMGUI
// pass (every OnGUI, via GuiPass.Run) drawn on top. Both record into one GlGuiBackend batch that
// is flushed once at the end, so the 2D pass costs one VBO upload and a few draw calls per frame.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Uwp.Backend.SilkGL.Gui
{
    public sealed class GuiFramePass : IDisposable
    {
        private readonly Action _drawAllOnGui;
        private GlGuiBackend? _backend;

        /// <param name="drawAllOnGui">Invokes every MonoBehaviour.OnGUI. May be null (no IMGUI).</param>
        public GuiFramePass(Action? drawAllOnGui)
        {
            _drawAllOnGui = drawAllOnGui ?? (() => { });
        }

        /// <summary>The GL backend, created on first Draw. Null before that.</summary>
        internal GlGuiBackend? Backend => _backend;

        /// <summary>Draws GUIElements then the IMGUI pass. Requires the GL context to be current.</summary>
        public void Draw(GlContext ctx)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            GlGuiBackend backend = _backend ??= new GlGuiBackend(ctx.Gl, ctx.Textures);

            float logicalW = Screen.width, logicalH = Screen.height;
            backend.BeginFrame(ctx.FramebufferWidth, ctx.FramebufferHeight, logicalW, logicalH);

            IGuiBackend previous = RenderHooks.Gui;
            RenderHooks.Gui = backend;
            try
            {
                DrawGuiElements(backend, logicalH);
                GuiPass.Run(_drawAllOnGui);
            }
            finally
            {
                RenderHooks.Gui = previous;
            }

            backend.EndFrame();
        }

        public void Dispose()
        {
            _backend?.Dispose();
            _backend = null;
        }

        /// <summary>Stable ascending sort by depth. Ties keep scene order.</summary>
        internal static IEnumerable<T> OrderByDepth<T>(IEnumerable<T> items, Func<T, float> depth)
        {
            return items.OrderBy(depth);
        }

        /// <summary>Converts a bottom-left-origin screen rect (shim GUIElement space) to IMGUI top-left space.</summary>
        internal static Rect ToTopLeftOrigin(Rect bottomLeft, float screenHeight)
        {
            return new Rect(bottomLeft.x, screenHeight - (bottomLeft.y + bottomLeft.height), bottomLeft.width, bottomLeft.height);
        }

        private static void DrawGuiElements(GlGuiBackend backend, float screenHeight)
        {
            var elements = new List<GUIElement>();
            foreach (GUITexture t in UnityEngine.Object.FindObjectsOfType<GUITexture>())
                if (t.isActiveAndEnabled) elements.Add(t);
            foreach (GUIText t in UnityEngine.Object.FindObjectsOfType<GUIText>())
                if (t.isActiveAndEnabled) elements.Add(t);

            foreach (GUIElement element in OrderByDepth(elements, e => e.transform.position.z))
            {
                if (element is GUITexture gt)
                {
                    if (gt.texture == null) continue;
                    Rect r = ToTopLeftOrigin(gt.GetScreenRectForInset(), screenHeight);
                    backend.DrawTexture(r, gt.texture, gt.color);
                }
                else if (element is GUIText gtext)
                {
                    if (string.IsNullOrEmpty(gtext.text)) continue;
                    // GetScreenRect measures through RenderHooks.Gui (this backend) and applies the anchor.
                    Rect r = ToTopLeftOrigin(gtext.GetScreenRect(null), screenHeight);
                    backend.DrawText(r, gtext.text, gtext.font, gtext.fontSize, gtext.fontStyle,
                                      AlignmentToAnchor(gtext.alignment), gtext.color, false);
                }
            }
        }

        private static TextAnchor AlignmentToAnchor(TextAlignment alignment)
        {
            switch (alignment)
            {
                case TextAlignment.Center: return TextAnchor.UpperCenter;
                case TextAlignment.Right: return TextAnchor.UpperRight;
                default: return TextAnchor.UpperLeft;
            }
        }
    }
}
