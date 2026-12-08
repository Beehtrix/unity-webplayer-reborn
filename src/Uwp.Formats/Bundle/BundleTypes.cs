using System;
using System.Collections.Generic;
using System.IO;

namespace Uwp.Formats.Bundle;

/// <summary>
/// Recognized Unity bundle container signatures.
/// </summary>
public enum BundleSignature
{
    UnityWeb,
    UnityRaw,
    UnityFS
}

/// <summary>
/// Compression algorithms used in Unity bundle blocks and headers.
/// </summary>
public enum CompressionType
{
    None = 0,
    Lzma = 1,
    Lz4 = 2,
    Lz4HC = 3,
    Lzham = 4
}

/// <summary>
/// Archive bitflags for UnityFS (and v6+ UnityWeb/UnityRaw) bundles.
/// </summary>
[Flags]
public enum ArchiveFlags : uint
{
    None = 0,
    CompressionTypeMask = 0x3F,
    BlocksAndDirectoryInfoCombined = 0x40,
    BlocksInfoAtTheEnd = 0x80,
    OldWebPluginCompatibility = 0x100,
    BlockInfoNeedPaddingAtStart = 0x200
}

/// <summary>
/// Describes a single storage block in a UnityFS bundle.
/// </summary>
public readonly record struct StorageBlock(uint UncompressedSize, uint CompressedSize, ushort Flags)
{
    public CompressionType Compression => (CompressionType)(Flags & (ushort)ArchiveFlags.CompressionTypeMask);
}

/// <summary>
/// Describes a directory entry in a bundle's logical data stream.
/// </summary>
public readonly record struct BundleDirectoryNode(long Offset, long Size, uint Flags, string Path);

/// <summary>
/// Parsed header metadata for legacy (UnityWeb/UnityRaw v1-v5) and UnityFS (v6+) bundles.
/// </summary>
public sealed class BundleHeader
{
    public required BundleSignature Signature { get; init; }
    public required string RawSignature { get; init; }
    public uint FormatVersion { get; init; }
    public string UnityVersion { get; init; } = string.Empty;
    public string UnityRevision { get; init; } = string.Empty;
    public long Size { get; init; }
    public uint CompressedBlocksInfoSize { get; init; }
    public uint UncompressedBlocksInfoSize { get; init; }
    public ArchiveFlags Flags { get; init; }
    public uint MinimumStreamedBytes { get; init; }
    public uint HeaderSize { get; init; }
    public uint NumberOfLevelsToDownloadBeforeStreaming { get; init; }
    public int LevelCount { get; init; }
    public uint FileInfoHeaderSize { get; init; }
    public byte[]? Hash { get; init; }
    public uint Crc { get; init; }

    public CompressionType BlocksInfoCompression =>
        (CompressionType)((uint)Flags & (uint)ArchiveFlags.CompressionTypeMask);
}

/// <summary>
/// Represents an extracted/readable file entry inside a Unity bundle.
/// </summary>
public sealed class BundleEntry
{
    private readonly byte[] _backingBuffer;
    private readonly Func<bool> _isDisposed;

    internal BundleEntry(string path, long offset, long size, uint flags, byte[] backingBuffer, Func<bool> isDisposed)
    {
        Path = path;
        Offset = offset;
        Size = size;
        Flags = flags;
        _backingBuffer = backingBuffer;
        _isDisposed = isDisposed;
    }

    public string Path { get; }
    public long Offset { get; }
    public long Size { get; }
    public uint Flags { get; }

    /// <summary>
    /// Opens a read-only stream over this entry's slice of the logical bundle data.
    /// </summary>
    public Stream OpenStream()
    {
        if (_isDisposed())
        {
            throw new ObjectDisposedException(nameof(BundleFile));
        }

        return new MemoryStream(_backingBuffer, checked((int)Offset), checked((int)Size), writable: false, publiclyVisible: false);
    }

    /// <summary>
    /// Reads all bytes of this entry into a new array.
    /// </summary>
    public byte[] ReadAllBytes()
    {
        if (_isDisposed())
        {
            throw new ObjectDisposedException(nameof(BundleFile));
        }

        byte[] copy = new byte[checked((int)Size)];
        Buffer.BlockCopy(_backingBuffer, checked((int)Offset), copy, 0, copy.Length);
        return copy;
    }
}

/// <summary>
/// Represents a parsed Unity bundle container with its header, blocks, directory nodes, and readable entries.
/// </summary>
public sealed class BundleFile : IDisposable
{
    private readonly byte[] _logicalData;
    private bool _disposed;

    internal BundleFile(
        BundleHeader header,
        IReadOnlyList<StorageBlock> blocks,
        IReadOnlyList<BundleDirectoryNode> directoryNodes,
        byte[] logicalData)
    {
        Header = header;
        Blocks = blocks;
        DirectoryNodes = directoryNodes;
        _logicalData = logicalData;

        var entries = new List<BundleEntry>(directoryNodes.Count);
        foreach (BundleDirectoryNode node in directoryNodes)
        {
            entries.Add(new BundleEntry(node.Path, node.Offset, node.Size, node.Flags, _logicalData, () => _disposed));
        }

        Entries = entries.AsReadOnly();
    }

    public BundleHeader Header { get; }
    public IReadOnlyList<StorageBlock> Blocks { get; }
    public IReadOnlyList<BundleDirectoryNode> DirectoryNodes { get; }
    public IReadOnlyList<BundleEntry> Entries { get; }

    public BundleEntry? FindEntry(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (BundleEntry entry in Entries)
        {
            if (string.Equals(entry.Path, path, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }

    public void Dispose()
    {
        _disposed = true;
    }
}
