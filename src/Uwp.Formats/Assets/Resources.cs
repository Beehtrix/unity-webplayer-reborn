#nullable enable

using Uwp.Formats.Serialized;

namespace Uwp.Formats.Assets;

public sealed record Texture2D(
    string Name,
    int Width,
    int Height,
    int TextureFormat,
    int MipCount,
    bool MipMap,
    byte[] ImageData,
    StreamInfo? StreamData)
{
    public static Texture2D Decode(TypeTreeObject o)
    {
        // "image data" is inline; when empty, the pixels live in m_StreamData (.resS).
        var image = Tt.BytesField(o, "image data");
        return new Texture2D(
            Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
            Width: Tt.Get<int>(o, "m_Width"),
            Height: Tt.Get<int>(o, "m_Height"),
            TextureFormat: Tt.Get<int>(o, "m_TextureFormat"),
            MipCount: Tt.Get<int>(o, "m_MipCount"),
            MipMap: Tt.Get<bool>(o, "m_MipMap"),
            ImageData: image,
            StreamData: Tt.ReadStreamInfo(Tt.Raw(o, "m_StreamData")));
    }
}

public sealed record SubMesh(
    long FirstByte,
    int IndexCount,
    int Topology,
    int BaseVertex,
    int FirstVertex,
    int VertexCount)
{
    public static SubMesh Decode(TypeTreeObject o) => new(
        FirstByte: Tt.Get<long>(o, "firstByte"),
        IndexCount: Tt.Get<int>(o, "indexCount"),
        Topology: Tt.Get<int>(o, "topology"),
        BaseVertex: Tt.Get<int>(o, "baseVertex"),
        FirstVertex: Tt.Get<int>(o, "firstVertex"),
        VertexCount: Tt.Get<int>(o, "vertexCount"));
}

/// <summary>
/// Mesh. Modern builds keep geometry in m_IndexBuffer and m_VertexData (raw bytes, channel layout in
/// m_VertexData.m_Channels, kept in <see cref="Raw"/>). Legacy builds keep flat arrays at top level.
/// </summary>
public sealed record Mesh(
    string Name,
    int VertexCount,
    int IndexFormat,
    byte[] IndexBuffer,
    byte[] VertexData,
    IReadOnlyList<Vector3> Vertices,
    IReadOnlyList<Vector3> Normals,
    IReadOnlyList<Vector2> UV0,
    int[] Triangles,
    IReadOnlyList<SubMesh> SubMeshes,
    TypeTreeObject Raw)
{
    public static Mesh Decode(TypeTreeObject o)
    {
        var vd = Tt.ObjField(o, "m_VertexData");
        var subs = new List<SubMesh>();
        foreach (var s in Tt.ListField(o, "m_SubMeshes"))
            if (s is TypeTreeObject st) subs.Add(SubMesh.Decode(st));

        var triangles = Tt.IntArray(Tt.Raw(o, "m_Triangles") ?? Tt.Raw(o, "m_Indices"));
        var indexBuffer = Tt.BytesField(o, "m_IndexBuffer");

        return new Mesh(
            Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
            VertexCount: Tt.Int(Tt.Raw(vd, "m_VertexCount") ?? Tt.Raw(o, "m_VertexCount")),
            IndexFormat: Tt.Get<int>(o, "m_IndexFormat"),
            IndexBuffer: indexBuffer,
            VertexData: Tt.BytesField(vd, "m_DataSize"),
            Vertices: Tt.Vector3List(Tt.Raw(o, "m_Vertices")),
            Normals: Tt.Vector3List(Tt.Raw(o, "m_Normals")),
            UV0: Tt.Vector2List(Tt.Raw(o, "m_UV0") ?? Tt.Raw(o, "m_UV")),
            Triangles: triangles,
            SubMeshes: subs,
            Raw: o);
    }
}

public sealed record TexEnv(PPtr TextureRef, Vector2 Scale, Vector2 Offset)
{
    public static TexEnv Decode(object? v)
    {
        var d = v as IDictionary<string, object?>;
        return new TexEnv(
            TextureRef: Tt.PPtrField(d, "m_Texture"),
            Scale: Tt.ReadVector2(Tt.Raw(d, "m_Scale")),
            Offset: Tt.ReadVector2(Tt.Raw(d, "m_Offset")));
    }
}

public sealed record Material(
    string Name,
    PPtr ShaderRef,
    IReadOnlyDictionary<string, TexEnv> TexEnvs,
    IReadOnlyDictionary<string, float> Floats,
    IReadOnlyDictionary<string, Color> Colors,
    TypeTreeObject Raw)
{
    /// <summary>Handles m_SavedProperties as KeyValuePair lists (new) or pair structs (old).</summary>
    public static Material Decode(TypeTreeObject o)
    {
        var saved = Tt.ObjField(o, "m_SavedProperties");

        var texEnvs = new Dictionary<string, TexEnv>();
        foreach (var kv in Tt.Map(Tt.Raw(saved, "m_TexEnvs")))
            if (kv.Key is string k) texEnvs[k] = TexEnv.Decode(kv.Value);

        var floats = new Dictionary<string, float>();
        foreach (var kv in Tt.Map(Tt.Raw(saved, "m_Floats")))
            if (kv.Key is string k) floats[k] = Tt.Float(kv.Value);

        var colors = new Dictionary<string, Color>();
        foreach (var kv in Tt.Map(Tt.Raw(saved, "m_Colors")))
            if (kv.Key is string k) colors[k] = Tt.ReadColor(kv.Value);

        return new Material(
            Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
            ShaderRef: Tt.PPtrField(o, "m_Shader"),
            TexEnvs: texEnvs,
            Floats: floats,
            Colors: colors,
            Raw: o);
    }
}

public sealed record Shader(string Name, string? ScriptText, byte[] ScriptBytes)
{
    public static Shader Decode(TypeTreeObject o)
    {
        var script = Tt.Raw(o, "m_Script");
        return new Shader(
            Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
            ScriptText: script is null ? null : Tt.TextOf(script),
            ScriptBytes: script switch
            {
                string s => System.Text.Encoding.UTF8.GetBytes(s),
                _ => Tt.Bytes(script),
            });
    }
}

public sealed record Font(
    string Name,
    byte[] FontData,
    int FontSize,
    float Ascent,
    float Descent,
    float LineSpacing,
    IReadOnlyList<string> FontNames)
{
    public static Font Decode(TypeTreeObject o) => new(
        Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
        FontData: Tt.BytesField(o, "m_FontData"),
        FontSize: Tt.Get<int>(o, "m_FontSize"),
        Ascent: Tt.Get<float>(o, "m_Ascent"),
        Descent: Tt.Get<float>(o, "m_Descent"),
        LineSpacing: Tt.Get<float>(o, "m_LineSpacing"),
        FontNames: Tt.StringList(Tt.Raw(o, "m_FontNames")));
}

public sealed record AudioClip(
    string Name,
    int Format,
    int Type,
    int Channels,
    int Frequency,
    int BitsPerSample,
    float Length,
    bool IsTrackerFormat,
    byte[] AudioData,
    StreamedResource? Resource)
{
    public static AudioClip Decode(TypeTreeObject o) => new(
        Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
        Format: Tt.Get<int>(o, "m_Format"),
        Type: Tt.Get<int>(o, "m_Type"),
        Channels: Tt.Get<int>(o, "m_Channels"),
        Frequency: Tt.Get<int>(o, "m_Frequency"),
        BitsPerSample: Tt.Get<int>(o, "m_BitsPerSample"),
        Length: Tt.Get<float>(o, "m_Length"),
        IsTrackerFormat: Tt.Get<bool>(o, "m_IsTrackerFormat"),
        AudioData: Tt.BytesField(o, "m_AudioData"),
        Resource: Tt.ReadStreamedResource(Tt.Raw(o, "m_Resource")));
}

public sealed record TextAsset(string Name, byte[] ScriptBytes, string ScriptText)
{
    public static TextAsset Decode(TypeTreeObject o)
    {
        var script = Tt.Raw(o, "m_Script");
        return new TextAsset(
            Name: Tt.Str(Tt.Raw(o, "m_Name")) ?? string.Empty,
            ScriptBytes: script switch
            {
                string s => System.Text.Encoding.UTF8.GetBytes(s),
                _ => Tt.Bytes(script),
            },
            ScriptText: Tt.TextOf(script));
    }
}
