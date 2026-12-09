using System;
using System.Collections.Generic;
using Xunit;

namespace UnityEngine.Tests
{
    /// <summary>
    /// GUIStyle's implicit conversion from a style name (issue #117), e.g. GUILayout.Label(text, "box").
    /// GUI.skin, Debug.Sink and RenderHooks.Gui are global, so each test installs its own skin, sink and
    /// backend and restores the previous ones in Dispose.
    /// </summary>
    public sealed class GUIStyleImplicitTests : IDisposable
    {
        private readonly GUISkin _previousSkin;
        private readonly IDebugSink _previousSink;
        private readonly IGuiBackend _previousGui;
        private readonly CapturingSink _sink = new CapturingSink();

        public GUIStyleImplicitTests()
        {
            _previousSkin = GUI.skin;
            _previousSink = Debug.Sink;
            _previousGui = RenderHooks.Gui;
            GUI.skin = new GUISkin();
            Debug.Sink = _sink;
        }

        public void Dispose()
        {
            RenderHooks.Gui = _previousGui;
            Debug.Sink = _previousSink;
            GUI.skin = _previousSkin;
        }

        private sealed class CapturingSink : IDebugSink
        {
            public readonly List<LogType> Types = new List<LogType>();
            public readonly List<string> Messages = new List<string>();

            public void Write(LogType type, string message, Object context)
            {
                Types.Add(type);
                Messages.Add(message);
            }

            public void DrawLine(Vector3 start, Vector3 end, Color color, float duration) { }

            public int ErrorsContaining(string text)
            {
                int n = 0;
                for (int i = 0; i < Messages.Count; i++)
                {
                    if (Types[i] == LogType.Error && Messages[i].Contains(text)) n++;
                }
                return n;
            }
        }

        private sealed class RecordingGui : IGuiBackend
        {
            public readonly List<string> Text = new List<string>();
            public readonly List<Rect> TextRects = new List<Rect>();

            public void FillRect(Rect rect, Color color, Texture texture) { }
            public void DrawTexture(Rect rect, Texture texture, Color tint) { }
            public void DrawText(Rect rect, string text, Font font, int fontSize, FontStyle fontStyle,
                                 TextAnchor anchor, Color color, bool wordWrap)
            {
                Text.Add(text);
                TextRects.Add(rect);
            }
            public Vector2 MeasureText(string text, Font font, int fontSize, FontStyle fontStyle)
            {
                return FixedAdvanceFontMetrics.Measure(text, fontSize);
            }
            public void SetClip(Rect? clip) { }
        }

        [Fact]
        public void KnownCustomName_ResolvesToTheSkinsStyle()
        {
            GUIStyle custom = new GUIStyle { name = "bug117-custom" };
            GUI.skin.customStyles = new[] { custom };

            GUIStyle resolved = "bug117-custom";

            Assert.Same(custom, resolved);
            Assert.Equal(0, _sink.ErrorsContaining("bug117"));
        }

        [Fact]
        public void BuiltInName_ResolvesToTheSkinsBuiltInStyle()
        {
            GUISkin skin = GUI.skin;

            GUIStyle box = "box";
            GUIStyle button = "button";

            Assert.Same(skin.box, box);
            Assert.Same(skin.button, button);
            Assert.Empty(_sink.Messages);
        }

        [Fact]
        public void Conversion_ResolvesThroughTheSkinCurrentAtCallTime()
        {
            GUIStyle firstCustom = new GUIStyle { name = "bug117-swap" };
            GUI.skin.customStyles = new[] { firstCustom };
            GUIStyle first = "bug117-swap";
            Assert.Same(firstCustom, first);

            GUIStyle replacementStyle = new GUIStyle { name = "bug117-swap" };
            GUISkin replacement = new GUISkin();
            replacement.customStyles = new[] { replacementStyle };
            GUI.skin = replacement;

            GUIStyle second = "bug117-swap";
            Assert.Same(replacementStyle, second);
            Assert.Equal(0, _sink.ErrorsContaining("bug117"));
        }

        [Fact]
        public void UnknownName_LogsOnceAndReturnsUsableFallback()
        {
            string name = "bug117-missing-" + Guid.NewGuid().ToString("N");

            GUIStyle first = name;
            GUIStyle second = name;

            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal(name, first.name);
            Assert.NotNull(first.normal);
            Assert.NotNull(first.padding);
            Assert.Null(first.normal.background);
            Assert.NotSame(GUI.skin.box, first);
            Assert.Equal(1, _sink.ErrorsContaining(name));
        }

        [Fact]
        public void NullAndEmptyNames_DoNotThrow()
        {
            string nullName = null;

            GUIStyle fromNull = nullName;
            GUIStyle fromEmpty = "";

            Assert.NotNull(fromNull);
            Assert.NotNull(fromEmpty);
            Assert.Equal(string.Empty, fromNull.name);
            Assert.Equal(string.Empty, fromEmpty.name);
            Assert.Null(GUI.skin.GetStyle(null));
            Assert.Null(GUI.skin.GetStyle(""));
        }

        [Fact]
        public void GUILayout_LabelAndButtonAcceptStyleNames()
        {
            RecordingGui gui = new RecordingGui();
            RenderHooks.Gui = gui;
            int clicks = 0;
            Action draw = () =>
            {
                GUILayout.Label("bug117 label", "box");
                if (GUILayout.Button("bug117 go", "button")) clicks++;
            };

            GuiPass.Run(draw);
            Assert.Contains("bug117 label", gui.Text);
            Assert.Contains("bug117 go", gui.Text);

            Rect go = gui.TextRects[gui.Text.IndexOf("bug117 go")];
            Event click = new Event(EventType.MouseUp);
            click.mousePosition = new Vector2(go.x + go.width / 2f, go.y + go.height / 2f);
            click.button = 0;
            GuiPass.Inject(click);
            GuiPass.Run(draw);

            Assert.Equal(1, clicks);
            Assert.Equal(0, _sink.ErrorsContaining("bug117"));
        }
    }
}
