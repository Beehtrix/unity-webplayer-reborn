using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Uwp.Formats.IO;

/// <summary>
/// Binary reader supporting configurable big-endian (default) and little-endian primitives,
/// null-terminated UTF-8 strings, exact byte reads, and stream alignment.
/// </summary>
public sealed class EndianBinaryReader : IDisposable
{
    private readonly bool _leaveOpen;
    private bool _disposed;

    public EndianBinaryReader(Stream stream, bool isBigEndian = true, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("Stream must be readable.", nameof(stream));
        }

        BaseStream = stream;
        IsBigEndian = isBigEndian;
        _leaveOpen = leaveOpen;
    }

    public Stream BaseStream { get; }

    public bool IsBigEndian { get; set; }

    public long Position
    {
        get => BaseStream.Position;
        set => BaseStream.Position = value;
    }

    public long Length => BaseStream.Length;

    public byte ReadByte()
    {
        int value = BaseStream.ReadByte();
        if (value < 0)
        {
            throw new InvalidDataException("Unexpected end of stream while reading byte.");
        }

        return (byte)value;
    }

    public byte[] ReadBytesExact(int count)
    {
        if (count < 0)
        {
            throw new InvalidDataException($"Invalid negative byte count: {count}.");
        }

        if (count == 0)
        {
            return Array.Empty<byte>();
        }

        byte[] buffer = new byte[count];
        ReadExact(buffer);
        return buffer;
    }

    public short ReadInt16()
    {
        Span<byte> buffer = stackalloc byte[2];
        ReadExact(buffer);
        return IsBigEndian
            ? BinaryPrimitives.ReadInt16BigEndian(buffer)
            : BinaryPrimitives.ReadInt16LittleEndian(buffer);
    }

    public ushort ReadUInt16()
    {
        Span<byte> buffer = stackalloc byte[2];
        ReadExact(buffer);
        return IsBigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(buffer)
            : BinaryPrimitives.ReadUInt16LittleEndian(buffer);
    }

    public int ReadInt32()
    {
        Span<byte> buffer = stackalloc byte[4];
        ReadExact(buffer);
        return IsBigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(buffer)
            : BinaryPrimitives.ReadInt32LittleEndian(buffer);
    }

    public uint ReadUInt32()
    {
        Span<byte> buffer = stackalloc byte[4];
        ReadExact(buffer);
        return IsBigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(buffer)
            : BinaryPrimitives.ReadUInt32LittleEndian(buffer);
    }

    public long ReadInt64()
    {
        Span<byte> buffer = stackalloc byte[8];
        ReadExact(buffer);
        return IsBigEndian
            ? BinaryPrimitives.ReadInt64BigEndian(buffer)
            : BinaryPrimitives.ReadInt64LittleEndian(buffer);
    }

    public ulong ReadUInt64()
    {
        Span<byte> buffer = stackalloc byte[8];
        ReadExact(buffer);
        return IsBigEndian
            ? BinaryPrimitives.ReadUInt64BigEndian(buffer)
            : BinaryPrimitives.ReadUInt64LittleEndian(buffer);
    }

    public string ReadCString(int maxLength = 4096)
    {
        if (maxLength <= 0)
        {
            throw new InvalidDataException($"Invalid maxLength for C-string: {maxLength}.");
        }

        using var ms = new MemoryStream();
        while (true)
        {
            int b = BaseStream.ReadByte();
            if (b < 0)
            {
                throw new InvalidDataException("Unexpected end of stream while reading null-terminated string.");
            }

            if (b == 0)
            {
                break;
            }

            if (ms.Length >= maxLength)
            {
                throw new InvalidDataException($"Null-terminated string exceeded maximum length of {maxLength} bytes.");
            }

            ms.WriteByte((byte)b);
        }

        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    public void Align(int alignment)
    {
        if (alignment <= 0)
        {
            throw new InvalidDataException($"Alignment must be positive, got {alignment}.");
        }

        if (alignment == 1)
        {
            return;
        }

        long remainder = BaseStream.Position % alignment;
        if (remainder == 0)
        {
            return;
        }

        long padding = alignment - remainder;
        if (BaseStream.CanSeek)
        {
            long target = BaseStream.Position + padding;
            if (target > BaseStream.Length)
            {
                throw new InvalidDataException("Unexpected end of stream while aligning.");
            }

            BaseStream.Position = target;
        }
        else
        {
            for (long i = 0; i < padding; i++)
            {
                ReadByte();
            }
        }
    }

    public bool ReadBoolean() => ReadByte() != 0;

    public float ReadSingle() => BitConverter.UInt32BitsToSingle(ReadUInt32());

    public double ReadDouble() => BitConverter.UInt64BitsToDouble(ReadUInt64());

    private void ReadExact(Span<byte> destination)
    {
        int totalRead = 0;
        while (totalRead < destination.Length)
        {
            int read = BaseStream.Read(destination.Slice(totalRead));
            if (read == 0)
            {
                throw new InvalidDataException(
                    $"Unexpected end of stream: expected {destination.Length} bytes, got {totalRead}.");
            }

            totalRead += read;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (!_leaveOpen)
        {
            BaseStream.Dispose();
        }
    }
}
