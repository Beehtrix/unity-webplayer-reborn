#nullable enable

using System.Collections.Generic;

namespace Uwp.Formats.Serialized;

/// <summary>One flattened TypeTree node (depth-first order, <see cref="Level"/> = nesting depth).</summary>
public sealed record TypeTreeNode(
    string Type,
    string Name,
    int ByteSize,
    int Index,
    int TypeFlags,
    int Version,
    int MetaFlag,
    int Level);

/// <summary>
/// Deserialized value of a TypeTree-described object. Conventions (shared by all decoders):
/// struct/class => <see cref="TypeTreeObject"/> (field name -> value, insertion ordered);
/// "Array"/vector => <see cref="List{T}"/> of object?; byte arrays (UInt8/char element) => byte[];
/// "string" => string; map => List of KeyValuePair&lt;object?, object?&gt;;
/// primitives => bool, sbyte, byte, short, ushort, int, uint, long, ulong, float, double;
/// PPtr&lt;T&gt; => TypeTreeObject with "m_FileID" (int) and "m_PathID" (long; widened from int32 in old formats).
/// </summary>
public sealed class TypeTreeObject : Dictionary<string, object?>
{
    public string TypeName { get; init; } = string.Empty;
}

/// <summary>A PPtr reference.</summary>
public readonly record struct PPtr(int FileId, long PathId)
{
    public bool IsNull => FileId == 0 && PathId == 0;
}
