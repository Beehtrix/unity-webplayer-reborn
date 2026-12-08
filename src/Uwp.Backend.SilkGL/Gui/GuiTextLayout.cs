// Pure text layout over a FontAtlas: line splitting, greedy word wrap, pair kerning,
// per-line horizontal alignment, lineSpacing/tabSize, and measurement.
// Used by both MeasureText and DrawText so they always agree.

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

        /// <summary>Block height: line count times effective line height.</summary>
        public float Height { get; }
    }

    internal static class GuiTextLayout
    {
        /// <summary>Default tab stop width in space advances (Unity GUIText tabSize default is 4).</summary>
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
        public static TextLayoutResult Layout(FontAtlas atlas, string text, float wrapWidth, float horizontalFactor,
                                              float lineSpacing = 1f, float tabSize = TabSpaces)
        {
            if (atlas == null) throw new ArgumentNullException(nameof(atlas));
            string normalized = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');

            List<string> lines = new List<string>();
            foreach (string raw in normalized.Split('\n'))
            {
                if (wrapWidth > 0f) lines.AddRange(WrapLine(atlas, raw, wrapWidth, tabSize));
                else lines.Add(raw);
            }

            float[] widths = lines.Select(line => LineWidth(atlas, line, tabSize)).ToArray();
            float blockWidth = wrapWidth > 0f ? wrapWidth : widths.Max();
            float effectiveLineSpacing = lineSpacing > 0f ? lineSpacing : 1f;
            float lineHeight = atlas.LineHeight * effectiveLineSpacing;

            List<LaidOutGlyph> glyphs = new List<LaidOutGlyph>();
            for (int i = 0; i < lines.Count; i++)
            {
                float x = (blockWidth - widths[i]) * horizontalFactor;
                float baseline = i * lineHeight + atlas.Ascent;
                int prevCp = -1;
                foreach (char ch in lines[i])
                {
                    int cp = ch;
                    if (cp == '\t')
                    {
                        x += TabAdvance(atlas, tabSize);
                        prevCp = -1;
                        continue;
                    }
                    if (prevCp >= 0) x += atlas.Kerning(prevCp, cp);
                    glyphs.Add(new LaidOutGlyph(cp, x, baseline));
                    x += atlas.Advance(cp);
                    prevCp = cp;
                }
            }

            return new TextLayoutResult(glyphs, blockWidth, lines.Count * lineHeight);
        }

        /// <summary>Text size in pixels without wrapping (x = widest line, y = line count times effective line height).</summary>
        public static (float Width, float Height) Measure(FontAtlas atlas, string text,
                                                          float lineSpacing = 1f, float tabSize = TabSpaces)
        {
            if (string.IsNullOrEmpty(text)) return (0f, 0f);
            TextLayoutResult r = Layout(atlas, text, 0f, 0f, lineSpacing, tabSize);
            return (r.Width, r.Height);
        }

        /// <summary>Sum of advances (including pair kerning) of a single line; no newline handling.</summary>
        public static float LineWidth(FontAtlas atlas, string line, float tabSize = TabSpaces)
        {
            float width = 0f;
            int prevCp = -1;
            foreach (char ch in line)
            {
                if (ch == '\t')
                {
                    width += TabAdvance(atlas, tabSize);
                    prevCp = -1;
                    continue;
                }
                int cp = ch;
                if (prevCp >= 0) width += atlas.Kerning(prevCp, cp);
                width += atlas.Advance(cp);
                prevCp = cp;
            }
            return width;
        }

        private static float TabAdvance(FontAtlas atlas, float tabSize)
        {
            float spaces = tabSize >= 0f ? tabSize : TabSpaces;
            return spaces * atlas.Advance(' ');
        }

        /// <summary>Greedy wrap at spaces; a word longer than the width is broken at character level.</summary>
        private static List<string> WrapLine(FontAtlas atlas, string line, float maxWidth, float tabSize)
        {
            List<string> result = new List<string>();
            StringBuilder current = new StringBuilder();
            float width = 0f;
            int prevCp = -1;

            foreach (char ch in line)
            {
                float StepFor(int prev)
                {
                    if (ch == '\t') return TabAdvance(atlas, tabSize);
                    float k = prev >= 0 ? atlas.Kerning(prev, ch) : 0f;
                    return k + atlas.Advance(ch);
                }

                float step = StepFor(prevCp);
                while (width + step > maxWidth && current.Length > 0)
                {
                    string soFar = current.ToString();
                    int space = soFar.LastIndexOf(' ');
                    if (space >= 0)
                    {
                        result.Add(soFar.Substring(0, space));
                        string rest = soFar.Substring(space + 1);
                        current.Clear().Append(rest);
                        width = LineWidth(atlas, rest, tabSize);
                        prevCp = rest.Length > 0 && rest[rest.Length - 1] != '\t' ? rest[rest.Length - 1] : -1;
                    }
                    else
                    {
                        result.Add(soFar);
                        current.Clear();
                        width = 0f;
                        prevCp = -1;
                    }
                    step = StepFor(prevCp);
                }

                current.Append(ch);
                width += step;
                prevCp = ch == '\t' ? -1 : ch;
            }
            result.Add(current.ToString());
            return result;
        }
    }
}
