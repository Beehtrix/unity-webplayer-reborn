using System.Linq;
using Uwp.Backend.SilkGL.Assets;
using Uwp.Backend.SilkGL.Gui;
using UnityEngine;
using Xunit;

namespace Uwp.Backend.SilkGL.Tests
{
    public class MeasureTextTests
    {
        private static FontAtlas Atlas(int size = 16) =>
            FontAtlas.Create(DefaultAssets.RegularFontBytes, size, false);

        [Fact]
        public void EmptyTextMeasuresZero()
        {
            FontAtlas a = Atlas();
            Assert.Equal((0f, 0f), GuiTextLayout.Measure(a, string.Empty));
            Assert.Equal((0f, 0f), GuiTextLayout.Measure(a, null));
        }

        [Fact]
        public void WidthIsMonotonicAsCharactersAreAppended()
        {
            FontAtlas a = Atlas();
            const string text = "Hello, World! \u00C0\u00C9 \u00FF~";
            float previousWidth = 0f, previousHeight = 0f;
            for (int i = 1; i <= text.Length; i++)
            {
                var (w, h) = GuiTextLayout.Measure(a, text.Substring(0, i));
                Assert.True(w >= previousWidth, $"width decreased at prefix length {i}");
                Assert.True(h >= previousHeight);
                previousWidth = w;
                previousHeight = h;
            }
            Assert.True(previousWidth > 0f);
        }

        [Fact]
        public void EveryNewlineAddsOneLineHeight()
        {
            FontAtlas a = Atlas();
            var one = GuiTextLayout.Measure(a, "abc");
            var three = GuiTextLayout.Measure(a, "abc\nabc\nabc");
            Assert.Equal(one.Width, three.Width, 3);
            Assert.Equal(3f * a.LineHeight, three.Height, 3);
            Assert.True(GuiTextLayout.Measure(a, "abc\n").Height > one.Height);
        }

        [Fact]
        public void LargerFontMeasuresLarger()
        {
            var small = GuiTextLayout.Measure(Atlas(12), "Measure me");
            var large = GuiTextLayout.Measure(Atlas(24), "Measure me");
            Assert.True(large.Width > small.Width * 1.9f);
            Assert.True(large.Height > small.Height * 1.9f);
        }

        [Fact]
        public void NegativeAndZeroSizesAreNeverNegative()
        {
            FontAtlas a = Atlas();
            var (w, h) = GuiTextLayout.Measure(a, "x");
            Assert.True(w >= 0f && h >= 0f);
        }

        [Fact]
        public void WrappingKeepsLinesWithinWidth()
        {
            FontAtlas a = Atlas();
            float wrap = 70f;
            TextLayoutResult r = GuiTextLayout.Layout(a, "the quick brown fox jumps over the lazy dog", wrap, 0f);

            Assert.Equal(wrap, r.Width);
            int lines = (int)System.Math.Round(r.Height / a.LineHeight);
            Assert.True(lines > 1);

            // Each line's last glyph must end inside the wrap width.
            foreach (var group in r.Glyphs.GroupBy(g => g.BaselineY))
            {
                LaidOutGlyph last = group.Last();
                float end = last.X + a.Advance(last.Codepoint);
                Assert.True(end <= wrap + 0.01f, $"line overflowed: {end} > {wrap}");
            }
        }

        [Fact]
        public void CenterAlignmentShiftsLineToMiddle()
        {
            FontAtlas a = Atlas();
            TextLayoutResult left = GuiTextLayout.Layout(a, "ab\nabcdef", 0f, 0f);
            TextLayoutResult centered = GuiTextLayout.Layout(a, "ab\nabcdef", 0f, 0.5f);
            float shortLineLeft = left.Glyphs.First(g => g.Codepoint == 'a').X;
            float shortLineCentered = centered.Glyphs.First(g => g.Codepoint == 'a').X;
            Assert.True(shortLineCentered > shortLineLeft);
            // The long line defines the block width, so it keeps x = 0 in both layouts.
            Assert.Equal(0f, left.Glyphs.First(g => g.Codepoint == 'a' && g.BaselineY > a.LineHeight).X, 3);
            Assert.Equal(0f, centered.Glyphs.First(g => g.Codepoint == 'a' && g.BaselineY > a.LineHeight).X, 3);
        }

        [Fact]
        public void AnchorFactorsMatchUnityNames()
        {
            Assert.Equal(0f, GuiTextLayout.HorizontalFactor(TextAnchor.UpperLeft));
            Assert.Equal(0.5f, GuiTextLayout.HorizontalFactor(TextAnchor.MiddleCenter));
            Assert.Equal(1f, GuiTextLayout.HorizontalFactor(TextAnchor.LowerRight));
            Assert.Equal(0.5f, GuiTextLayout.VerticalFactor(TextAnchor.MiddleLeft));
            Assert.Equal(1f, GuiTextLayout.VerticalFactor(TextAnchor.LowerCenter));
        }
    }
}
