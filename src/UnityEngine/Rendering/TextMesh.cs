// UnityEngine shim: TextMesh component (3D text). Stored state only. Glyph layout and drawing are not
// implemented; the renderer does not draw TextMesh yet (tracked separately). The members are the ones the
// test bundles bind (text, font, fontSize, fontStyle, characterSize, lineSpacing, tabSize, offsetZ, anchor,
// alignment, color, richText). The serialized fields have the same names with an m_ prefix (see
// BuiltinComponentFactory), so hydration writes these properties directly.
//
// Default values: the initial state mirrors the GUIText shim (white color, line spacing 1, tab size 4).
// Unity's own defaults for these properties were not verified against a Unity 3.x bundle; the serialized
// values in the bundles overwrite them on load.

namespace UnityEngine
{
    public partial class TextMesh
    {
        public TextMesh()
        {
            text = string.Empty;
            color = new Color(1f, 1f, 1f, 1f);
            lineSpacing = 1f;
            tabSize = 4f;
        }

        /// <summary>The string shown by the text mesh. Stored as set; no layout is performed.</summary>
        public string text { get; set; }

        /// <summary>Font used to lay out the text. Null when the bundle does not reference one.</summary>
        public Font font { get; set; }

        /// <summary>Font size in points. 0 means the font's own default size.</summary>
        public int fontSize { get; set; }

        /// <summary>Style applied to the font (normal, bold, italic, bold and italic).</summary>
        public FontStyle fontStyle { get; set; }

        /// <summary>Scale of the characters in world units.</summary>
        public float characterSize { get; set; }

        /// <summary>Multiplier applied to the distance between lines.</summary>
        public float lineSpacing { get; set; }

        /// <summary>Width of a tab character, in characters.</summary>
        public float tabSize { get; set; }

        /// <summary>Offset of the text along the local Z axis.</summary>
        public float offsetZ { get; set; }

        /// <summary>Which point of the text is placed at the transform position (vertical and horizontal).</summary>
        public TextAnchor anchor { get; set; }

        /// <summary>Alignment of the lines relative to each other.</summary>
        public TextAlignment alignment { get; set; }

        /// <summary>Tint applied to the characters.</summary>
        public Color color { get; set; }

        /// <summary>True when the text parses the rich text markup.</summary>
        public bool richText { get; set; }
    }
}
