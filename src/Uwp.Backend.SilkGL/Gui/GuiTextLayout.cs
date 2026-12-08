// Pure text layout over a FontAtlas: line splitting, greedy word wrap, per-line horizontal
// alignment, and measurement. Used by both MeasureText and DrawText so they always agree.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Uwp.Backend.SilkGL.Gui
{
    internal readonly struct LaidOutGlyph
    {
        public LaidOutGlyph(int codepoint, float x, float baselineY)
        {
            Codepoint = codepoint;
            X = x;
            BaselineY = baselineY;
        }

        public int Codepoint { get; }

        /// <summary>Pen x relative to the block's left edge.</summary>
        public float X { get; }

        /// <summary>Baseline y relative to the block's top edge.</summary>
        public float BaselineY { get; }
    }

    internal sealed class TextLayoutResult
    {
        public TextLayoutResult(List<LaidOutGlyph> glyphs, float width, float height)
        {
            Glyphs = glyphs;
            Width = width;
            Height = height;
        }

        public List<LaidOutGlyph> Glyphs { get; }

        /// <summary>Block width: the wrap width when wrapping, else the widest line.</summary>
        public float Width { get; }

        /// <summary>Block height: line count times LineHeight.</summary>
        public float Height { get; }
    }

    internal static class GuiTextLayout
    {
        /// <summary>Tab stop width in space advances (Unity GUIText tabSize default is 4).</summary>
        public const int TabSpaces = 4;

        public static float HorizontalFactor(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperCenter: case TextAnchor.MiddleCenter: case TextAnchor.LowerCenter:
                    return 0.5f;
                case TextAnchor.UpperRight: case TextAnchor.MiddleRight: case TextAnchor.LowerRight:
                    return 1f;
                default:
                    return 0f;
            }
        }

        public static float VerticalFactor(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.MiddleLeft: case TextAnchor.MiddleCenter: case TextAnchor.MiddleRight:
                    return 0.5f;
                case TextAnchor.LowerLeft: case TextAnchor.LowerCenter: case TextAnchor.LowerRight:
                    return 1f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Lays out text. wrapWidth &lt;= 0 disables wrapping. horizontalFactor (0 left, 0.5 center, 1 right)
        /// aligns each line inside the block.
        /// </summary>
        public static TextLayoutResult Layout(FontAtlas atlas, string text, float wrapWidth, float horizontalFactor)
        {
            if (atlas == null) throw new ArgumentNullException(nameof(atlas));
            string normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');

            List<string> lines = new List<string>();
            foreach (string raw in normalized.Split('\n'))
            {
                if (wrapWidth > 0f) lines.AddRange(WrapLine(atlas, raw, wrapWidth));
                else lines.Add(raw);
            }

            float[] widths = lines.Select(line => LineWidth(atlas, line)).ToArray();
            float blockWidth = wrapWidth > 0f ? wrapWidth : widths.Max();
            float lineHeight = atlas.LineHeight;

            List<LaidOutGlyph> glyphs = new List<LaidOutGlyph>();
            for (int i = 0; i < lines.Count; i++)
            {
                float x = (blockWidth - widths[i]) * horizontalFactor;
                float baseline = i * lineHeight + atlas.Ascent;
                foreach (char ch in lines[i])
                {
                    int cp = ch;
                    if (cp == '\t')
                    {
                        x += TabAdvance(atlas);
                        continue;
                    }
                    glyphs.Add(new LaidOutGlyph(cp, x, baseline));
                    x += atlas.Advance(cp);
                }
            }

            return new TextLayoutResult(glyphs, blockWidth, lines.Count * lineHeight);
        }

        /// <summary>Text size in pixels without wrapping (x = widest line, y = line count times LineHeight).</summary>
        public static (float Width, float Height) Measure(FontAtlas atlas, string text)
        {
            if (string.IsNullOrEmpty(text)) return (0f, 0f);
            TextLayoutResult r = Layout(atlas, text, 0f, 0f);
            return (r.Width, r.Height);
        }

        /// <summary>Sum of advances of a single line; no newline handling (callers split lines first).</summary>
        public static float LineWidth(FontAtlas atlas, string line)
        {
            float width = 0f;
            foreach (char ch in line)
                width += ch == '\t' ? TabAdvance(atlas) : atlas.Advance(ch);
            return width;
        }

        private static float TabAdvance(FontAtlas atlas) => TabSpaces * atlas.Advance(' ');

        /// <summary>Greedy wrap at spaces; a word longer than the width is broken at character level.</summary>
        private static List<string> WrapLine(FontAtlas atlas, string line, float maxWidth)
        {
            List<string> result = new List<string>();
            StringBuilder current = new StringBuilder();
            float width = 0f;
            foreach (char ch in line)
            {
                float advance = ch == '\t' ? TabAdvance(atlas) : atlas.Advance(ch);
                while (width + advance > maxWidth && current.Length > 0)
                {
                    string soFar = current.ToString();
                    int space = soFar.LastIndexOf(' ');
                    if (space > 0)
                    {
                        result.Add(soFar.Substring(0, space));
                        string rest = soFar.Substring(space + 1);
                        current.Clear().Append(rest);
                        width = LineWidth(atlas, rest);
                    }
                    else
                    {
                        result.Add(soFar);
                        current.Clear();
                        width = 0f;
                    }
                }
                current.Append(ch);
                width += advance;
            }
            result.Add(current.ToString());
            return result;
        }
    }
}
