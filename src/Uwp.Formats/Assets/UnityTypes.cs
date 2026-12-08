#nullable enable

namespace Uwp.Formats.Assets;

public readonly record struct Vector2(float X, float Y);

public readonly record struct Vector3(float X, float Y, float Z);

public readonly record struct Vector4(float X, float Y, float Z, float W);

public readonly record struct Quaternion(float X, float Y, float Z, float W);

/// <summary>RGBA color as stored by Unity (floats, 0..1 for LDR).</summary>
public readonly record struct Color(float R, float G, float B, float A);

public readonly record struct Rect(float X, float Y, float Width, float Height);

/// <summary>External data location (Texture2D m_StreamData / sounds stored in .resS/.resource files).</summary>
public sealed record StreamInfo(string Path, long Offset, long Size);

/// <summary>AudioClip m_Resource (StreamedResource).</summary>
public sealed record StreamedResource(string Source, long Offset, long Size);
