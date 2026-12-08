// CPU-side glyph atlas baked with StbTrueTypeSharp. One atlas per (face, pixel size).
// Covers ASCII and Latin-1 (U+0020..U+00FF). Atlas row 0 is the top row of the image.
// No GPU code here; GlGuiBackend uploads CreateRgba() once per atlas.

using System;
using StbTrueTypeSharp;
using stbtt_bakedchar = StbTrueTypeSharp.StbTrueType.stbtt_bakedchar;
using stbtt_fontinfo = StbTrueTypeSharp.StbTrueType.stbtt_fontinfo;

namespace Uwp.Backend.SilkGL.Gui
{
    /// <summary>Metrics of one baked glyph. Atlas rect is in texels (top-left origin).</summary>
    internal readonly struct GlyphMetrics
    {
        public GlyphMetrics(float x0, float y0, float x1, float y1, float xOff, float yOff, float advance)
        {
            X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; XOff = xOff; YOff = yOff; Advance = advance;
        }

        public float X0 { get; }
        public float Y0 { get; }
        public float X1 { get; }
        public float Y1 { get; }

        /// <summary>Offset of the glyph's top-left corner from the pen position on the baseline (y grows down).</summary>
        public float XOff { get; }
        public float YOff { get; }

        public float Advance { get; }
    }

    internal sealed class FontAtlas
    {
        public const int FirstChar = 32;
        public const int LastChar = 255;
        private const int MaxAtlasDimension = 4096;
        private const int MinAtlasDimension = 256;

        private readonly GlyphMetrics[] _glyphs;
        private readonly byte[] _alpha;
        private readonly stbtt_fontinfo _fontInfo;
        private readonly float _scale;

        private FontAtlas(int pixelSize, bool bold, int width, int height, byte[] alpha,
                          float ascent, float descent, float lineGap, GlyphMetrics[] glyphs,
                          stbtt_fontinfo fontInfo, float scale)
        {
            PixelSize = pixelSize;
            Bold = bold;
            Width = width;
            Height = height;
            _alpha = alpha;
            Ascent = ascent;
            Descent = descent;
            LineGap = lineGap;
            _glyphs = glyphs;
            _fontInfo = fontInfo;
            _scale = scale;
        }

        /// <summary>Requested em size in pixels.</summary>
        public int PixelSize { get; }

        public bool Bold { get; }

        public int Width { get; }

        public int Height { get; }

        /// <summary>Distance from the baseline up to the top of the line box (positive).</summary>
        public float Ascent { get; }

        /// <summary>Distance from the baseline down to the bottom of the line box (negative).</summary>
        public float Descent { get; }

        public float LineGap { get; }

        /// <summary>Distance between baselines of consecutive lines.</summary>
        public float LineHeight => Ascent - Descent + LineGap;

        /// <summary>Coverage bytes, Width*Height, row 0 = top.</summary>
        public byte[] Alpha => _alpha;

        /// <summary>Metrics for a code point. Anything outside the baked range maps to '?'.</summary>
        public GlyphMetrics Glyph(int codepoint)
        {
            if (codepoint < FirstChar || codepoint > LastChar) codepoint = '?';
            return _glyphs[codepoint - FirstChar];
        }

        public float Advance(int codepoint) => Glyph(codepoint).Advance;

        /// <summary>Pair-kerning adjustment in pixels between two adjacent codepoints.</summary>
        public float Kerning(int leftCodepoint, int rightCodepoint)
        {
            if (leftCodepoint < FirstChar || leftCodepoint > LastChar) leftCodepoint = '?';
            if (rightCodepoint < FirstChar || rightCodepoint > LastChar) rightCodepoint = '?';
            return StbTrueType.stbtt_GetCodepointKernAdvance(_fontInfo, leftCodepoint, rightCodepoint) * _scale;
        }

        /// <summary>RGBA8 image: white RGB, alpha = glyph coverage. Upload as-is.</summary>
        public byte[] CreateRgba()
        {
            byte[] rgba = new byte[_alpha.Length * 4];
            for (int i = 0, j = 0; i < _alpha.Length; i++, j += 4)
            {
                rgba[j] = 255;
                rgba[j + 1] = 255;
                rgba[j + 2] = 255;
                rgba[j + 3] = _alpha[i];
            }
            return rgba;
        }

        /// <summary>Bakes the atlas. The atlas starts at 256x256 and doubles until every glyph fits.</summary>
        /// <param name="ttf">TrueType/OpenType file bytes (single face).</param>
        /// <param name="pixelSize">Em size in pixels (at least 1).</param>
        /// <param name="bold">Recorded on the atlas for cache keys; the face is whatever <paramref name="ttf"/> is.</param>
        public static unsafe FontAtlas Create(byte[] ttf, int pixelSize, bool bold)
        {
            if (ttf == null) throw new ArgumentNullException(nameof(ttf));
            if (pixelSize < 1) throw new ArgumentOutOfRangeException(nameof(pixelSize));

            stbtt_fontinfo info = StbTrueType.CreateFont(ttf, 0);
            int ascent, descent, lineGap;
            StbTrueType.stbtt_GetFontVMetrics(info, &ascent, &descent, &lineGap);
            float scale = StbTrueType.stbtt_ScaleForPixelHeight(info, pixelSize);

            int count = LastChar - FirstChar + 1;
            for (int dim = MinAtlasDimension; dim <= MaxAtlasDimension; dim *= 2)
            {
                byte[] pixels = new byte[dim * dim];
                stbtt_bakedchar[] baked = new stbtt_bakedchar[count];
                if (!StbTrueType.stbtt_BakeFontBitmap(ttf, 0, pixelSize, pixels, dim, dim, FirstChar, count, baked))
                    continue;
                // The bake's return value does not reliably report overflow, so check that every
                // printable ASCII glyph received an atlas rectangle; otherwise grow the atlas.
                if (!AllPrintableAsciiPlaced(baked))
                    continue;

                GlyphMetrics[] glyphs = new GlyphMetrics[count];
                for (int i = 0; i < count; i++)
                {
                    stbtt_bakedchar c = baked[i];
                    float w = c.x1 - c.x0;
                    float h = c.y1 - c.y0;
                    glyphs[i] = new GlyphMetrics(c.x0, c.y0, c.x0 + w, c.y0 + h,
                                                 c.xoff, c.yoff, c.xadvance);
                }

                return new FontAtlas(pixelSize, bold, dim, dim, pixels,
                                     ascent * scale, descent * scale, lineGap * scale, glyphs,
                                     info, scale);
            }

            throw new InvalidOperationException(
                $"Glyphs for {pixelSize}px do not fit a {MaxAtlasDimension}x{MaxAtlasDimension} atlas.");
        }

        private static bool AllPrintableAsciiPlaced(stbtt_bakedchar[] baked)
        {
            for (int cp = 33; cp <= 126; cp++)
            {
                stbtt_bakedchar c = baked[cp - FirstChar];
                if (c.x1 <= c.x0 || c.y1 <= c.y0) return false;
            }
            return true;
        }
    }
}
