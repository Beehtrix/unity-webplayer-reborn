using System;

namespace Uwp.Formats.Serialized;

/// <summary>
/// One serialized type entry from the metadata type table. <see cref="Tree"/> is null when the file
/// was written without type trees (enableTypeTree == false).
/// </summary>
/// <param name="ClassId">Unity class id (negative values are script-backed types).</param>
/// <param name="IsStripped">Stripped flag (format v16+; false before that).</param>
/// <param name="ScriptTypeIndex">Index into the script types table, or -1 when absent (v17+; -1 before).</param>
/// <param name="ScriptId">16-byte script hash, present for classId &lt; 0 or 114 (MonoBehaviour), v13+.</param>
/// <param name="OldTypeHash">16-byte type hash, v13+.</param>
/// <param name="Tree">Decoded type tree, or null when the file has no type trees.</param>
public sealed record SerializedType(
    int ClassId,
    bool IsStripped,
    short ScriptTypeIndex,
    byte[]? ScriptId,
    byte[]? OldTypeHash,
    TypeTree? Tree);

/// <summary>
/// One entry in the object table.
/// </summary>
/// <param name="PathId">Object id, unique within the file.</param>
/// <param name="ByteStart">Absolute file offset of the object's data (table byteStart + header dataOffset).</param>
/// <param name="ByteSize">Length of the object's data in bytes.</param>
/// <param name="TypeId">Raw type field from the object table (index into <see cref="SerializedFile.Types"/>).</param>
/// <param name="ClassId">Unity class id. Taken from the object table for format &lt; 16, otherwise from the type.</param>
/// <param name="Type">Resolved type, or null when the type index could not be resolved.</param>
public sealed record ObjectInfo(
    long PathId,
    long ByteStart,
    uint ByteSize,
    int TypeId,
    int ClassId,
    SerializedType? Type);

/// <summary>
/// One external file reference from the externals table.
/// </summary>
/// <param name="AssetPath">The tempEmpty string (format 6+). Usually empty.</param>
/// <param name="Guid">Guid of the referenced asset (16 bytes, as stored).</param>
/// <param name="Type">Asset type field.</param>
/// <param name="PathName">Path of the referenced file, as stored.</param>
public sealed record FileIdentifier(string AssetPath, Guid Guid, int Type, string PathName);

/// <summary>
/// One entry from the script types table (format 11+). Identifies the script a
/// <see cref="SerializedType.ScriptTypeIndex"/> refers to.
/// </summary>
/// <param name="LocalSerializedFileIndex">Index into the externals table (0 = this file).</param>
/// <param name="LocalIdentifierInFile">Identifier in that file (i64 for format 14+, i32 before).</param>
public readonly record struct ScriptTypeRef(int LocalSerializedFileIndex, long LocalIdentifierInFile);
