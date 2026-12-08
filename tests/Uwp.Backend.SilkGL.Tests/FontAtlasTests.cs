using System;
using System.Linq;
using Uwp.Backend.SilkGL.Assets;
using Uwp.Backend.SilkGL.Gui;
using UnityEngine;
using Xunit;

namespace Uwp.Backend.SilkGL.Tests
{
    public class FontAtlasTests
    {
        [Fact]
        public void EmbeddedFontsLoad()
        {
            Assert.True(DefaultAssets.RegularFontBytes.Length > 1000);
            Assert.True(DefaultAssets.BoldFontBytes.Length > 1000);
            // TrueType magic: 00 01 00 00
            Assert.Equal(new byte[] { 0, 1, 0, 0 }, DefaultAssets.RegularFontBytes.Take(4).ToArray());
        }

        [Fact]
        public void LineMetricsScaleWithSize()
        {
            FontAtlas a = FontAtlas.Create(DefaultAssets.RegularFontBytes, 16, false);
            Assert.True(a.Ascent > 0f);
            Assert.True(a.Descent < 0f);
            Assert.InRange(a.LineHeight, 16f, 32f);

            FontAtlas big = FontAtlas.Create(DefaultAssets.RegularFontBytes, 32, false);
            Assert.True(big.LineHeight > a.LineHeight * 1.9f);
        }

        [Fact]
        public void AtlasIsSquarePowerOfTwoWithMatchingBuffers()
        {
            FontAtlas a = FontAtlas.Create(DefaultAssets.RegularFontBytes, 20, false);
            Assert.Equal(a.Width, a.Height);
            Assert.Equal(0, a.Width & (a.Width - 1));
            Assert.Equal(a.Width * a.Height, a.Alpha.Length);
            Assert.Equal(a.Alpha.Length * 4, a.CreateRgba().Length);
        }

        [Fact]
        public void LargeSizeGrowsAtlasInsteadOfFailing()
        {
            FontAtlas a = FontAtlas.Create(DefaultAssets.RegularFontBytes, 128, false);
            Assert.True(a.Width >= 256);
            Assert.Equal(0, a.Width & (a.Width - 1));
            Assert.True(a.Glyph('M').Advance > 0f);
        }

        [Fact]
        public void GlyphsHaveInkAndAdvances()
        {
            FontAtlas a = FontAtlas.Create(DefaultAssets.RegularFontBytes, 24, false);
            GlyphMetrics g = a.Glyph('A');
            Assert.True(g.Advance > 0f);
            Assert.True(g.X1 > g.X0 && g.Y1 > g.Y0);

            // The atlas rectangle of 'A' must contain non-zero coverage.
            int coverage = 0;
            for (int y = (int)g.Y0; y < (int)g.Y1; y++)
                for (int x = (int)g.X0; x < (int)g.X1; x++)
                    coverage += a.Alpha[y * a.Width + x] > 0 ? 1 : 0;
            Assert.True(coverage > 20);

            Assert.True(a.Advance(' ') > 0f);
            Assert.True(a.Advance(' ') < a.Advance('M'));
        }

        [Fact]
        public void OutOfRangeCodepointsUseQuestionMark()
        {
            FontAtlas a = FontAtlas.Create(DefaultAssets.RegularFontBytes, 16, false);
            Assert.Equal(a.Advance('?'), a.Advance(0x4E2D));
        }

        [Fact]
        public void CacheKeysByBoldAndNormalizedSize()
        {
            FontAtlasCache cache = new FontAtlasCache(DefaultAssets.RegularFontBytes, DefaultAssets.BoldFontBytes);

            FontAtlas a = cache.Get(FontStyle.Normal, 16);
            Assert.Same(a, cache.Get(FontStyle.Normal, 16));
            Assert.False(a.Bold);

            FontAtlas italic = cache.Get(FontStyle.Italic, 16);
            Assert.Same(a, italic);

            FontAtlas bold = cache.Get(FontStyle.Bold, 16);
            Assert.True(bold.Bold);
            Assert.NotSame(a, bold);
            Assert.Same(bold, cache.Get(FontStyle.BoldAndItalic, 16));

            // fontSize 0 means the default size.
            Assert.Equal(FontAtlasCache.DefaultPixelSize, cache.Get(FontStyle.Normal, 0).PixelSize);
            Assert.Same(cache.Get(FontStyle.Normal, 0), cache.Get(FontStyle.Normal, FontAtlasCache.DefaultPixelSize));
            Assert.Equal(3, cache.Count);
        }

        [Fact]
        public void CacheEvictsLeastRecentlyUsedAndCapsSize()
        {
            Assert.Equal(FontAtlasCache.MaxPixelSize, FontAtlasCache.NormalizeSize(9999));

            var evicted = new System.Collections.Generic.List<(bool Bold, int Size)>();
            var cache = new FontAtlasCache(DefaultAssets.RegularFontBytes, DefaultAssets.BoldFontBytes,
                                           maxEntries: 2, onEvict: key => evicted.Add(key));

            FontAtlas a12 = cache.Get(false, 12);
            FontAtlas a16 = cache.Get(false, 16);
            // Touch 12 so 16 becomes least recently used.
            Assert.Same(a12, cache.Get(false, 12));

            FontAtlas a20 = cache.Get(false, 20);
            Assert.Equal(2, cache.Count);
            Assert.Single(evicted);
            Assert.Equal((false, 16), evicted[0]);
            Assert.NotNull(a16);
            Assert.NotNull(a20);
        }
    }
}
