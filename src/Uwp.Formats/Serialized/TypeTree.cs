#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Uwp.Formats.IO;

namespace Uwp.Formats.Serialized;

/// <summary>
/// A flattened TypeTree (depth-first; <see cref="TypeTreeNode.Level"/> gives nesting depth).
/// Reads the legacy recursive layout (format &lt; 10) and the blob layout (format &gt;= 10 with blob).
/// </summary>
public sealed class TypeTree
{
    private const int MaxNodeCount = 1 << 20;
    private const int MaxStringBufferSize = 16 << 20;
    private const int MaxLegacyDepth = 512;
    private const uint CommonStringFlag = 0x80000000u;

    public TypeTree(IReadOnlyList<TypeTreeNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        Nodes = nodes;
    }

    public IReadOnlyList<TypeTreeNode> Nodes { get; }

    /// <summary>
    /// Reads a legacy recursive TypeTree. Each node is: type cstring, name cstring, byteSize i32, index i32,
    /// isArray i32, version i32, metaFlag i32, childCount i32, then the children (recursively).
    /// </summary>
    public static TypeTree ReadLegacy(EndianBinaryReader r, int formatVersion)
    {
        ArgumentNullException.ThrowIfNull(r);
        var nodes = new List<TypeTreeNode>();
        ReadLegacyNode(r, nodes, 0);
        return new TypeTree(nodes);
    }

    /// <summary>
    /// Reads a blob TypeTree (format 12+, and 10 when blob-encoded): nodeCount i32, stringBufferSize i32,
    /// nodes, then the string buffer. Offsets with the high bit set index the built-in common string table.
    /// </summary>
    public static TypeTree ReadBlob(EndianBinaryReader r, int formatVersion)
    {
        ArgumentNullException.ThrowIfNull(r);

        int nodeCount = r.ReadInt32();
        int stringBufferSize = r.ReadInt32();
        if (nodeCount < 0 || nodeCount > MaxNodeCount)
        {
            throw new InvalidDataException($"Invalid TypeTree node count: {nodeCount}.");
        }

        if (stringBufferSize < 0 || stringBufferSize > MaxStringBufferSize)
        {
            throw new InvalidDataException($"Invalid TypeTree string buffer size: {stringBufferSize}.");
        }

        var raw = new (int Version, int Level, int TypeFlags, uint TypeOff, uint NameOff, int ByteSize, int Index, int MetaFlag)[nodeCount];
        for (int i = 0; i < nodeCount; i++)
        {
            int version = r.ReadUInt16();
            int level = r.ReadByte();
            int typeFlags = r.ReadByte();
            uint typeOff = r.ReadUInt32();
            uint nameOff = r.ReadUInt32();
            int byteSize = r.ReadInt32();
            int index = r.ReadInt32();
            int metaFlag = r.ReadInt32();
            if (formatVersion >= 19)
            {
                r.ReadUInt64(); // refTypeHash: not needed for decoding.
            }

            raw[i] = (version, level, typeFlags, typeOff, nameOff, byteSize, index, metaFlag);
        }

        byte[] buffer = r.ReadBytesExact(stringBufferSize);

        var nodes = new List<TypeTreeNode>(nodeCount);
        foreach (var n in raw)
        {
            nodes.Add(new TypeTreeNode(
                ResolveString(buffer, n.TypeOff),
                ResolveString(buffer, n.NameOff),
                n.ByteSize,
                n.Index,
                n.TypeFlags,
                n.Version,
                n.MetaFlag,
                n.Level));
        }

        return new TypeTree(nodes);
    }

    private static void ReadLegacyNode(EndianBinaryReader r, List<TypeTreeNode> nodes, int level)
    {
        if (level > MaxLegacyDepth)
        {
            throw new InvalidDataException("TypeTree nesting exceeds the maximum depth.");
        }

        if (nodes.Count >= MaxNodeCount)
        {
            throw new InvalidDataException("TypeTree node count exceeds the maximum.");
        }

        string type = r.ReadCString();
        string name = r.ReadCString();
        int byteSize = r.ReadInt32();
        int index = r.ReadInt32();
        int isArray = r.ReadInt32();
        int version = r.ReadInt32();
        int metaFlag = r.ReadInt32();
        int childCount = r.ReadInt32();
        if (childCount < 0 || childCount > MaxNodeCount)
        {
            throw new InvalidDataException($"Invalid TypeTree child count: {childCount}.");
        }

        nodes.Add(new TypeTreeNode(type, name, byteSize, index, isArray, version, metaFlag, level));
        for (int i = 0; i < childCount; i++)
        {
            ReadLegacyNode(r, nodes, level + 1);
        }
    }

    private static string ResolveString(byte[] buffer, uint offset)
    {
        if ((offset & CommonStringFlag) != 0)
        {
            return UnityCommonStrings.Resolve(offset & ~CommonStringFlag);
        }

        if (offset >= (uint)buffer.Length)
        {
            throw new InvalidDataException($"TypeTree string offset {offset} is outside the string buffer.");
        }

        int end = Array.IndexOf(buffer, (byte)0, (int)offset);
        if (end < 0)
        {
            end = buffer.Length;
        }

        return Encoding.UTF8.GetString(buffer, (int)offset, end - (int)offset);
    }
}

/// <summary>
/// The built-in Unity string table used by blob TypeTrees. Offsets are byte positions into the
/// concatenation of NUL-terminated strings (each entry occupies UTF-8 length + 1 bytes).
/// [verify] The ordering below is from memory of the public list of common strings; confirm against
/// sample files whose TypeTrees reference offsets with the high bit set.
/// </summary>
internal static class UnityCommonStrings
{
    private static readonly string[] Table =
    {
        "AABB", "AnimationClip", "AnimationCurve", "AnimationState", "Array", "Base", "BitField", "bitset",
        "bool", "char", "ColorRGBA", "Component", "data", "deque", "double", "dynamic_array",
        "FastPropertyName", "first", "float", "Font", "GameObject", "Generic Mono", "GradientNEW", "GUID",
        "GUIStyle", "int", "list", "long long", "map", "Matrix4x4f", "NavMeshSettings", "MonoBehaviour",
        "MonoScript", "m_Curve", "m_ObjectHideFlags", "m_PrefabInternal", "m_PrefabParentObject", "m_Script",
        "m_StaticEditorFlags", "m_Type", "m_Version", "Object", "pair", "PPtr<Component>", "PPtr<GameObject>",
        "PPtr<Material>", "PPtr<MonoBehaviour>", "PPtr<MonoScript>", "PPtr<Object>", "PPtr<Prefab>",
        "PPtr<Sprite>", "PPtr<TextAsset>", "PPtr<Texture>", "PPtr<Texture2D>", "PPtr<Transform>", "Prefab",
        "Quaternionf", "Rectf", "RectInt", "RectOffset", "second", "short", "size", "SInt16", "SInt32",
        "SInt64", "SInt8", "staticvector", "string", "TextAsset", "TextMesh", "Texture", "Texture2D",
        "Transform", "TypelessData", "UInt16", "UInt32", "UInt64", "UInt8", "unsigned int",
        "unsigned long long", "unsigned short", "vector", "Vector2f", "Vector3f", "Vector4f",
        "m_ScriptingClassIdentifier", "Gradient", "Type*", "int2_storage", "int3_storage", "BoundsInt",
        "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "FileSize", "Hash128",
    };

    private static readonly Dictionary<uint, string> ByOffset = BuildOffsets();

    /// <summary>Resolves a common-string byte offset (high bit already cleared).</summary>
    public static string Resolve(uint offset)
    {
        if (ByOffset.TryGetValue(offset, out string? value))
        {
            return value;
        }

        throw new InvalidDataException($"Unknown Unity common string offset: {offset}.");
    }

    private static Dictionary<uint, string> BuildOffsets()
    {
        var map = new Dictionary<uint, string>(Table.Length);
        uint offset = 0;
        foreach (string s in Table)
        {
            map[offset] = s;
            offset += (uint)Encoding.UTF8.GetByteCount(s) + 1u;
        }

        return map;
    }
}
