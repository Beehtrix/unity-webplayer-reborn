using System;
using System.Buffers.Binary;
using System.IO;
using K4os.Compression.LZ4;
using SharpCompress.Compressors.LZMA;
using Uwp.Formats.Bundle;

namespace Uwp.Formats.Compression;

/// <summary>
/// Decompresses Unity bundle headers and storage blocks across None, LZMA (legacy and UnityFS),
/// LZ4, and LZ4HC formats.
/// </summary>
public static class BundleDecompressor
{
    /// <summary>
    /// Decompresses a legacy UnityWeb LZMA payload:
    /// 5-byte LZMA properties + 8-byte little-endian uncompressed size + compressed payload.
    /// </summary>
    public static byte[] DecompressLegacyLzma(byte[] compressedData)
    {
        ArgumentNullException.ThrowIfNull(compressedData);
        return DecompressLegacyLzma(compressedData.AsSpan());
    }

    /// <summary>
    /// Decompresses a legacy UnityWeb LZMA payload:
    /// 5-byte LZMA properties + 8-byte little-endian uncompressed size + compressed payload.
    /// </summary>
    public static byte[] DecompressLegacyLzma(ReadOnlySpan<byte> compressedData)
    {
        if (compressedData.Length < 13)
        {
            throw new InvalidDataException(
                $"Legacy LZMA stream too short ({compressedData.Length} bytes; expected at least 13-byte header).");
        }

        byte[] properties = compressedData.Slice(0, 5).ToArray();
        long uncompressedSize = BinaryPrimitives.ReadInt64LittleEndian(compressedData.Slice(5, 8));
        if (uncompressedSize < 0 || uncompressedSize > int.MaxValue)
        {
            throw new InvalidDataException($"Invalid legacy LZMA uncompressed size: {uncompressedSize}.");
        }

        if (uncompressedSize == 0)
        {
            return Array.Empty<byte>();
        }

        byte[] payload = compressedData.Slice(13).ToArray();
        return DecodeLzmaPayload(properties, payload, (int)uncompressedSize);
    }

    /// <summary>
    /// Decompresses a UnityFS blocksInfo or storage block payload.
    /// For <see cref="CompressionType.Lzma"/> with <paramref name="isUnityFsBlock"/> = true,
    /// expects 5-byte LZMA properties + compressed payload (no 8-byte size header).
    /// </summary>
    public static byte[] Decompress(
        byte[] compressedData,
        int uncompressedSize,
        CompressionType compressionType,
        bool isUnityFsBlock = true)
    {
        ArgumentNullException.ThrowIfNull(compressedData);
        return Decompress(compressedData.AsSpan(), uncompressedSize, compressionType, isUnityFsBlock);
    }

    /// <summary>
    /// Decompresses a UnityFS blocksInfo or storage block payload.
    /// </summary>
    public static byte[] Decompress(
        ReadOnlySpan<byte> compressedData,
        int uncompressedSize,
        CompressionType compressionType,
        bool isUnityFsBlock = true)
    {
        if (uncompressedSize < 0)
        {
            throw new InvalidDataException($"Invalid negative uncompressed size: {uncompressedSize}.");
        }

        switch (compressionType)
        {
            case CompressionType.None:
            {
                if (compressedData.Length != uncompressedSize)
                {
                    throw new InvalidDataException(
                        $"Uncompressed block size mismatch: expected {uncompressedSize} bytes, got {compressedData.Length}.");
                }

                return compressedData.ToArray();
            }

            case CompressionType.Lz4:
            case CompressionType.Lz4HC:
            {
                if (uncompressedSize == 0)
                {
                    return Array.Empty<byte>();
                }

                byte[] output = new byte[uncompressedSize];
                int decoded = LZ4Codec.Decode(compressedData, output);
                if (decoded != uncompressedSize)
                {
                    throw new InvalidDataException(
                        $"LZ4 decompression failed: expected {uncompressedSize} bytes, decoded {decoded}.");
                }

                return output;
            }

            case CompressionType.Lzma:
            {
                if (!isUnityFsBlock)
                {
                    byte[] result = DecompressLegacyLzma(compressedData);
                    if (result.Length != uncompressedSize)
                    {
                        throw new InvalidDataException(
                            $"Legacy LZMA size mismatch: expected {uncompressedSize} bytes, got {result.Length}.");
                    }

                    return result;
                }

                if (compressedData.Length < 5)
                {
                    throw new InvalidDataException(
                        $"UnityFS LZMA block too short ({compressedData.Length} bytes; expected 5-byte properties).");
                }

                if (uncompressedSize == 0)
                {
                    return Array.Empty<byte>();
                }

                byte[] properties = compressedData.Slice(0, 5).ToArray();
                byte[] payload = compressedData.Slice(5).ToArray();
                return DecodeLzmaPayload(properties, payload, uncompressedSize);
            }

            case CompressionType.Lzham:
            default:
                throw new NotSupportedException($"Compression type '{compressionType}' ({(int)compressionType}) is not supported.");
        }
    }

    private static byte[] DecodeLzmaPayload(byte[] properties, byte[] payload, int uncompressedSize)
    {
        using var inputStream = new MemoryStream(payload, writable: false);
        using var lzmaStream = LzmaStream.Create(properties, inputStream, payload.Length, uncompressedSize, false);

        byte[] output = new byte[uncompressedSize];
        int totalRead = 0;
        while (totalRead < uncompressedSize)
        {
            int read = lzmaStream.Read(output, totalRead, uncompressedSize - totalRead);
            if (read == 0)
            {
                throw new InvalidDataException(
                    $"Unexpected end of LZMA stream: expected {uncompressedSize} bytes, decoded {totalRead}.");
            }

            totalRead += read;
        }

        return output;
    }
}
