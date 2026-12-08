#nullable enable

using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using UE = UnityEngine;

namespace Uwp.Backend.SilkGL.Textures;

/// <summary>
/// GL texture cache for shim textures. Uploads happen lazily inside <see cref="Get"/>, which the renderer calls
/// on the window thread during RenderFrame.
/// </summary>
/// <remarks>
/// Supported uploads: RGBA32, ARGB32, RGB24, Alpha8 (converted to RGBA8, mips via glGenerateMipmap when
/// mipCount &gt; 1), DXT1 and DXT5 (mip chain uploaded as-is through GL_EXT_texture_compression_s3tc when the
/// extension is present, otherwise decoded on the CPU to RGBA8), and RGB565 / ARGB4444 / RGBA4444 (decoded to RGBA8).
/// Anything else, and null, maps to the 1x1 white texture.
/// Row order: Unity stores rows bottom first, which is what GL expects for t = 0 at the bottom, so no flip is applied.
/// Wrap maps Repeat/Clamp/Mirror to GL; MirrorOnce is approximated with ClampToEdge (no GL 3.3 equivalent).
/// Textures are cached by reference. Call <see cref="Invalidate"/> to re-upload on the next Get.
/// Known limit: entries are not evicted when a shim texture is destroyed; they are freed on <see cref="Dispose"/>.
/// </remarks>
internal sealed unsafe class GlTextureCache : IGlTextureCache
{
    private const uint GL_COMPRESSED_RGB_S3TC_DXT1_EXT = 0x83F0;
    private const uint GL_COMPRESSED_RGBA_S3TC_DXT5_EXT = 0x83F3;
    private const uint GL_CLAMP_TO_EDGE = 0x812F;
    private const uint GL_MIRRORED_REPEAT = 0x8370;
    private const uint GL_NEAREST_MIPMAP_NEAREST = 0x2700;
    private const uint GL_LINEAR_MIPMAP_NEAREST = 0x2701;
    private const uint GL_LINEAR_MIPMAP_LINEAR = 0x2703;

    private readonly GL _gl;
    private readonly ITextureDataSource _source;
    private readonly Dictionary<UE.Texture, Entry> _entries = new(ReferenceEqualityComparer.Instance);
    private uint _white;
    private bool _disposed;
    private bool? _s3tc;

    public GlTextureCache(GL gl, ITextureDataSource? source = null)
    {
        _gl = gl ?? throw new ArgumentNullException(nameof(gl));
        _source = source ?? new ShimTextureDataSource();
    }

    /// <summary>
    /// When true, DXT data is always decoded on the CPU even if S3TC is available. Useful for testing the fallback.
    /// </summary>
    public bool ForceCpuDecode { get; set; }

    /// <summary>True when GL_EXT_texture_compression_s3tc is exposed by the current context (queried once).</summary>
    public bool SupportsS3tc => _s3tc ??= QueryS3tc();

    public uint White
    {
        get
        {
            if (_white == 0) _white = CreateWhite();
            return _white;
        }
    }

    public uint Get(UE.Texture? texture)
    {
        ThrowIfDisposed();
        if (texture is null) return White;

        if (!_entries.TryGetValue(texture, out Entry? entry))
        {
            entry = new Entry(_gl.GenTexture());
            _entries[texture] = entry;
            entry.Dirty = true;
        }

        if (entry.Dirty)
        {
            entry.Dirty = false;
            if (entry.Name == 0) entry.Name = _gl.GenTexture();
            bool ok = Upload(entry.Name, texture);
            if (!ok)
            {
                _gl.DeleteTexture(entry.Name);
                entry.Name = 0;
                entry.Failed = true;
            }
        }

        return entry.Failed ? White : entry.Name;
    }

    /// <summary>Marks the texture dirty so the next Get re-uploads it. Unknown textures are ignored.</summary>
    public void Invalidate(UE.Texture texture)
    {
        if (texture is null) return;
        if (_entries.TryGetValue(texture, out Entry? entry))
        {
            entry.Dirty = true;
            entry.Failed = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (Entry entry in _entries.Values)
            if (entry.Name != 0) _gl.DeleteTexture(entry.Name);
        _entries.Clear();
        if (_white != 0) _gl.DeleteTexture(_white);
        _white = 0;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(GlTextureCache));
    }

    private bool QueryS3tc()
    {
        _gl.GetInteger(GetPName.NumExtensions, out int count);
        for (uint i = 0; i < (uint)count; i++)
        {
            string? name = _gl.GetStringS(StringName.Extensions, i);
            if (string.Equals(name, "GL_EXT_texture_compression_s3tc", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private uint CreateWhite()
    {
        uint name = _gl.GenTexture();
        byte[] white = { 255, 255, 255, 255 };
        int prev = BindTexture2D(name);
        try
        {
            Upload2D(0, 1, 1, white);
            SetParameters(1, UE.TextureWrapMode.Clamp, UE.FilterMode.Point);
        }
        finally
        {
            RestoreBinding(prev);
        }
        return name;
    }

    private bool Upload(uint name, UE.Texture texture)
    {
        TextureImage? img = _source.Resolve(texture);
        if (img is null || !UnityTextureFormat.IsSupported(img.UnityFormat)) return false;

        bool compressed = UnityTextureFormat.IsCompressed(img.UnityFormat);
        bool nativeDxt = compressed && !ForceCpuDecode && SupportsS3tc;
        int prev = BindTexture2D(name);
        try
        {
            if (compressed)
            {
                int levels = Math.Min(img.MipCount, img.Levels.Length);
                for (int level = 0; level < levels; level++)
                {
                    int w = UnityTextureFormat.MipDimension(img.Width, level);
                    int h = UnityTextureFormat.MipDimension(img.Height, level);
                    byte[] data = img.Levels[level];
                    if (nativeDxt)
                    {
                        int need = UnityTextureFormat.CompressedLevelBytes(img.UnityFormat, w, h);
                        if (data.Length < need) return false;
                        UploadCompressed(level, w, h, img.UnityFormat, data, need);
                    }
                    else
                    {
                        byte[]? rgba = TextureDecoders.DecodeCompressed(img.UnityFormat, w, h, data);
                        if (rgba is null) return false;
                        Upload2D(level, w, h, rgba);
                    }
                }
                SetParameters(levels, img.Wrap, img.Filter);
            }
            else
            {
                byte[]? rgba = TextureDecoders.ToRgba8(img.UnityFormat, img.Width, img.Height, img.Levels[0]);
                if (rgba is null) return false;
                Upload2D(0, img.Width, img.Height, rgba);
                if (img.MipCount > 1) _gl.GenerateMipmap(TextureTarget.Texture2D);
                SetParameters(img.MipCount, img.Wrap, img.Filter);
            }
        }
        catch (ArgumentException)
        {
            // Malformed level data: treat as unsupported and show white.
            return false;
        }
        finally
        {
            RestoreBinding(prev);
        }
        return true;
    }

    private void Upload2D(int level, int w, int h, byte[] rgba)
    {
        _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* p = rgba)
        {
            _gl.TexImage2D(TextureTarget.Texture2D, level, (int)InternalFormat.Rgba8,
                (uint)w, (uint)h, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        }
    }

    private void UploadCompressed(int level, int w, int h, int unityFormat, byte[] data, int size)
    {
        InternalFormat fmt = unityFormat == UnityTextureFormat.DXT1
            ? (InternalFormat)GL_COMPRESSED_RGB_S3TC_DXT1_EXT
            : (InternalFormat)GL_COMPRESSED_RGBA_S3TC_DXT5_EXT;
        fixed (byte* p = data)
        {
            _gl.CompressedTexImage2D(TextureTarget.Texture2D, level, fmt,
                (uint)w, (uint)h, 0, (uint)size, p);
        }
    }

    private void SetParameters(int mipCount, UE.TextureWrapMode wrap, UE.FilterMode filter)
    {
        bool mips = mipCount > 1;
        uint wrapMode = wrap switch
        {
            UE.TextureWrapMode.Clamp => GL_CLAMP_TO_EDGE,
            UE.TextureWrapMode.MirrorOnce => GL_CLAMP_TO_EDGE,
            UE.TextureWrapMode.Mirror => GL_MIRRORED_REPEAT,
            _ => (uint)GLEnum.Repeat,
        };
        uint minFilter;
        uint magFilter;
        switch (filter)
        {
            case UE.FilterMode.Point:
                magFilter = (uint)GLEnum.Nearest;
                minFilter = mips ? GL_NEAREST_MIPMAP_NEAREST : (uint)GLEnum.Nearest;
                break;
            case UE.FilterMode.Trilinear:
                magFilter = (uint)GLEnum.Linear;
                minFilter = mips ? GL_LINEAR_MIPMAP_LINEAR : (uint)GLEnum.Linear;
                break;
            default:
                magFilter = (uint)GLEnum.Linear;
                minFilter = mips ? GL_LINEAR_MIPMAP_NEAREST : (uint)GLEnum.Linear;
                break;
        }

        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)wrapMode);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)wrapMode);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)minFilter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)magFilter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMaxLevel, Math.Max(0, mipCount - 1));
    }

    private int BindTexture2D(uint name)
    {
        _gl.GetInteger(GetPName.TextureBinding2D, out int prev);
        _gl.BindTexture(TextureTarget.Texture2D, name);
        return prev;
    }

    private void RestoreBinding(int prev) => _gl.BindTexture(TextureTarget.Texture2D, (uint)prev);

    private sealed class Entry
    {
        public Entry(uint name)
        {
            Name = name;
        }

        public uint Name { get; set; }
        public bool Dirty { get; set; }
        public bool Failed { get; set; }
    }
}
