// Caches baked atlases per (bold, pixel size). Shim Font objects carry no font data, so every
// Font maps to the bundled Liberation Sans faces. Italic styles use the regular face.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Uwp.Backend.SilkGL.Gui
{
    internal sealed class FontAtlasCache
    {
        /// <summary>Size used when a text style leaves fontSize at 0 (matches the shim's measurement default).</summary>
        public const int DefaultPixelSize = 12;
        public const int MaxPixelSize = 256;

        private readonly byte[] _regular;
        private readonly byte[] _bold;
        private readonly Dictionary<(bool Bold, int Size), FontAtlas> _atlases = new Dictionary<(bool, int), FontAtlas>();

        public FontAtlasCache(byte[] regularTtf, byte[] boldTtf)
        {
            _regular = regularTtf ?? throw new ArgumentNullException(nameof(regularTtf));
            _bold = boldTtf ?? throw new ArgumentNullException(nameof(boldTtf));
        }

        public int Count => _atlases.Count;

        public static bool IsBold(FontStyle style) => style == FontStyle.Bold || style == FontStyle.BoldAndItalic;

        public static int NormalizeSize(int fontSize)
        {
            if (fontSize <= 0) return DefaultPixelSize;
            return Math.Min(fontSize, MaxPixelSize);
        }

        public FontAtlas Get(FontStyle style, int fontSize) => Get(IsBold(style), NormalizeSize(fontSize));

        public FontAtlas Get(bool bold, int pixelSize)
        {
            int size = NormalizeSize(pixelSize);
            if (_atlases.TryGetValue((bold, size), out FontAtlas? cached)) return cached;
            FontAtlas atlas = FontAtlas.Create(bold ? _bold : _regular, size, bold);
            _atlases.Add((bold, size), atlas);
            return atlas;
        }
    }
}
