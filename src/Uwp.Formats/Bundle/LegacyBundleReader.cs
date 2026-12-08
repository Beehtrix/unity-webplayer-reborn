using System;
using System.Collections.Generic;
using System.IO;
using Uwp.Formats.Compression;
using Uwp.Formats.IO;

namespace Uwp.Formats.Bundle;

/// <summary>
/// Parses legacy UnityWeb and UnityRaw bundle containers (format versions 1 through 5).
/// </summary>
public static class LegacyBundleReader
{
    private const int MaxLevelCount = 100_000;
    private const int MaxDirectoryNodes = 1_000_000;

    public static BundleFile Read(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);

        long startPosition = stream.Position;
        using var reader = new EndianBinaryReader(stream, isBigEndian: true, leaveOpen: leaveOpen);

        string rawSignature = reader.ReadCString(maxLength: 64);
        BundleSignature signature = rawSignature switch
        {
            "UnityWeb" => BundleSignature.UnityWeb,
            "UnityRaw" => BundleSignature.UnityRaw,
            _ => throw new InvalidDataException($"Unexpected legacy bundle signature: '{rawSignature}'.")
        };

        uint version = reader.ReadUInt32();
        if (version < 1 || version > 5)
        {
            throw new InvalidDataException(
                $"LegacyBundleReader only supports format versions 1-5, got {version}.");
        }

        string unityVersion = reader.ReadCString();
        string unityRevision = reader.ReadCString();

        byte[]? hash = null;
        uint crc = 0;
        if (version >= 4)
        {
            hash = reader.ReadBytesExact(16);
            crc = reader.ReadUInt32();
        }

        uint minimumStreamedBytes = reader.ReadUInt32();
        uint headerSize = reader.ReadUInt32();
        uint numberOfLevelsToDownloadBeforeStreaming = reader.ReadUInt32();

        int levelCount = reader.ReadInt32();
        if (levelCount < 0 || levelCount > MaxLevelCount)
        {
            throw new InvalidDataException($"Invalid legacy bundle level count: {levelCount}.");
        }

        var blocks = new List<StorageBlock>(levelCount);
        ushort blockFlags = signature == BundleSignature.UnityWeb
            ? (ushort)CompressionType.Lzma
            : (ushort)CompressionType.None;

        for (int i = 0; i < levelCount; i++)
        {
            uint compressedSize = reader.ReadUInt32();
            uint uncompressedSize = reader.ReadUInt32();
            blocks.Add(new StorageBlock(uncompressedSize, compressedSize, blockFlags));
        }

        uint completeFileSize = version >= 2 ? reader.ReadUInt32() : 0;
        uint fileInfoHeaderSize = version >= 3 ? reader.ReadUInt32() : 0;

        long targetPayloadOffset = startPosition + headerSize;
        if (targetPayloadOffset < reader.Position || targetPayloadOffset > reader.Length)
        {
            throw new InvalidDataException(
                $"Invalid legacy bundle headerSize ({headerSize}) for stream length {reader.Length}.");
        }

        reader.Position = targetPayloadOffset;

        long remaining = reader.Length - reader.Position;
        if (remaining < 0 || remaining > int.MaxValue)
        {
            throw new InvalidDataException($"Invalid legacy bundle payload size: {remaining}.");
        }

        byte[] rawPayload = reader.ReadBytesExact((int)remaining);
        byte[] logicalData = signature == BundleSignature.UnityWeb
            ? BundleDecompressor.DecompressLegacyLzma(rawPayload)
            : rawPayload;

        var directoryNodes = ParseDirectory(logicalData);

        var header = new BundleHeader
        {
            Signature = signature,
            RawSignature = rawSignature,
            FormatVersion = version,
            UnityVersion = unityVersion,
            UnityRevision = unityRevision,
            Size = completeFileSize > 0 ? completeFileSize : reader.Length - startPosition,
            MinimumStreamedBytes = minimumStreamedBytes,
            HeaderSize = headerSize,
            NumberOfLevelsToDownloadBeforeStreaming = numberOfLevelsToDownloadBeforeStreaming,
            LevelCount = levelCount,
            FileInfoHeaderSize = fileInfoHeaderSize,
            Hash = hash,
            Crc = crc
        };

        return new BundleFile(header, blocks.AsReadOnly(), directoryNodes.AsReadOnly(), logicalData);
    }

    private static List<BundleDirectoryNode> ParseDirectory(byte[] logicalData)
    {
        using var ms = new MemoryStream(logicalData, writable: false);
        using var dirReader = new EndianBinaryReader(ms, isBigEndian: true, leaveOpen: false);

        int nodeCount = dirReader.ReadInt32();
        if (nodeCount < 0 || nodeCount > MaxDirectoryNodes)
        {
            throw new InvalidDataException($"Invalid legacy bundle directory node count: {nodeCount}.");
        }

        var nodes = new List<BundleDirectoryNode>(nodeCount);
        for (int i = 0; i < nodeCount; i++)
        {
            string path = dirReader.ReadCString();
            uint offset = dirReader.ReadUInt32();
            uint size = dirReader.ReadUInt32();

            if ((long)offset + size > logicalData.Length)
            {
                throw new InvalidDataException(
                    $"Directory node '{path}' bounds [{offset}, {(long)offset + size}) exceed payload size {logicalData.Length}.");
            }

            nodes.Add(new BundleDirectoryNode(offset, size, 0, path));
        }

        return nodes;
    }
}
