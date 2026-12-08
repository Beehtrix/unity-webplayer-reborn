using System;
using System.IO;
using Uwp.Formats.IO;

namespace Uwp.Formats.Bundle;

/// <summary>
/// Public entry points for opening and parsing Unity .unity3d bundle containers.
/// </summary>
public static class BundleReader
{
    /// <summary>
    /// Opens a Unity bundle file from disk and parses its container structure.
    /// </summary>
    public static BundleFile Open(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using FileStream fs = File.OpenRead(path);
        return Read(fs, leaveOpen: false);
    }

    /// <summary>
    /// Reads and parses a Unity bundle from <paramref name="stream"/>, dispatching between
    /// legacy (UnityWeb/UnityRaw v1-v5) and UnityFS (UnityFS or v6+ UnityWeb/UnityRaw).
    /// </summary>
    public static BundleFile Read(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("Stream must be readable.", nameof(stream));
        }

        Stream workingStream = stream;
        bool disposeWorkingStream = !leaveOpen;

        if (!stream.CanSeek)
        {
            var buffered = new MemoryStream();
            stream.CopyTo(buffered);
            buffered.Position = 0;
            if (!leaveOpen)
            {
                stream.Dispose();
            }

            workingStream = buffered;
            disposeWorkingStream = true;
        }

        try
        {
            long startPosition = workingStream.Position;
            using var probe = new EndianBinaryReader(workingStream, isBigEndian: true, leaveOpen: true);
            string signature = probe.ReadCString(maxLength: 64);
            uint version = probe.ReadUInt32();
            workingStream.Position = startPosition;

            return signature switch
            {
                "UnityFS" => UnityFsBundleReader.Read(workingStream, leaveOpen: !disposeWorkingStream),
                "UnityWeb" or "UnityRaw" => version >= 6
                    ? UnityFsBundleReader.Read(workingStream, leaveOpen: !disposeWorkingStream)
                    : LegacyBundleReader.Read(workingStream, leaveOpen: !disposeWorkingStream),
                _ => throw new InvalidDataException($"Unknown Unity bundle signature: '{signature}'.")
            };
        }
        catch
        {
            if (disposeWorkingStream)
            {
                workingStream.Dispose();
            }

            throw;
        }
    }
}
