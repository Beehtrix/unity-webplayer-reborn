using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Uwp.Formats.Serialized;
using Xunit;

namespace Uwp.Formats.Tests;

/// <summary>
/// Tests for <see cref="SerializedFile"/> using synthetic files produced by <see cref="SerializedFileBuilder"/>.
/// The builder encodes the layout assumptions documented in SerializedFile.cs, so these tests check that the
/// parser and the builder agree; they do not prove agreement with Unity's own files (no samples are available).
/// </summary>
public class SerializedFileTests
{
    private const int ClassTexture2D = SerializedSpec.ClassTexture2D;
    private const int ClassMonoBehaviour = SerializedSpec.ClassMonoBehaviour;
    private const int ScriptIndex = SerializedSpec.ScriptIndex;

    public static IEnumerable<object[]> VersionMatrix()
    {
        for (uint v = SerializedFile.MinSupportedVersion; v <= SerializedFile.MaxSupportedVersion; v++)
        {
            foreach (bool bigEndian in new[] { true, false })
            {
                foreach (bool trees in new[] { true, false })
                {
                    // Before v13 there is no flag and trees are always present.
                    if (v < 13 && !trees)
                    {
                        continue;
                    }

                    yield return new object[] { v, bigEndian, trees };
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(VersionMatrix))]
    public void RoundTripsHeaderTablesAndObjects(uint version, bool bigEndian, bool trees)
    {
        SerializedSpec spec = SerializedSpec.Standard(version, bigEndian, trees);
        byte[] bytes = SerializedFileBuilder.Build(spec);

        SerializedFile file = SerializedFile.Parse(bytes, "synthetic.assets");

        Assert.Equal("synthetic.assets", file.Name);
        Assert.Equal((int)version, file.FormatVersion);
        Assert.Equal(bigEndian, file.IsBigEndian);
        Assert.Equal(version < 13 || trees, file.HasTypeTrees);
        Assert.Equal(version >= 8 ? spec.UnityVersion : string.Empty, file.UnityVersion);
        Assert.Equal(version >= 8 ? spec.TargetPlatform : 0, file.TargetPlatform);

        Assert.Equal(spec.Types.Count, file.Types.Count);
        Assert.Equal(spec.Objects.Count, file.Objects.Count);

        for (int i = 0; i < spec.Objects.Count; i++)
        {
            SerializedSpec.ObjectSpec want = spec.Objects[i];
            ObjectInfo got = file.Objects[i];

            Assert.Equal(want.PathId, got.PathId);
            Assert.Equal(want.TypeIndex, got.TypeId);
            Assert.Equal(spec.Types[want.TypeIndex].ClassId, got.ClassId);
            Assert.Same(file.Types[want.TypeIndex], got.Type);
            Assert.Equal((uint)want.Data.Length, got.ByteSize);
            Assert.Same(got, file.GetObject(want.PathId));
            Assert.True(file.GetObjectBytes(got).Span.SequenceEqual(want.Data));
        }

        Assert.Null(file.GetObject(-12345));

        Assert.Equal(spec.Externals.Count, file.Externals.Count);
        Assert.Equal(spec.Externals[0].Guid, file.Externals[0].Guid);
        Assert.Equal(spec.Externals[0].PathName, file.Externals[0].PathName);
        Assert.Equal(spec.Externals[0].Type, file.Externals[0].Type);

        Assert.Empty(file.ScriptTypes);
        Assert.Empty(file.RefTypes);
        Assert.Equal(spec.UserInfo, file.UserInformation);

        for (int i = 0; i < spec.Objects.Count; i++)
        {
            ObjectInfo o = file.Objects[i];
            if (file.HasTypeTrees)
            {
                var value = Assert.IsType<TypeTreeObject>(file.ReadObject(o));
                Assert.Equal(spec.Objects[i].IntValue, value["m_Value"]);
            }
            else
            {
                Assert.Throws<NotSupportedException>(() => file.ReadObject(o));
            }
        }
    }

    [Theory]
    [InlineData(15)]
    [InlineData(17)]
    public void TypeRecordFlagsFollowVersion(uint version)
    {
        byte[] bytes = SerializedFileBuilder.Build(SerializedSpec.Standard(version, bigEndian: false, trees: true));
        SerializedFile file = SerializedFile.Parse(bytes, "types");

        SerializedType texture = file.Types[0];
        SerializedType mono = file.Types[1];

        Assert.Equal(ClassTexture2D, texture.ClassId);
        Assert.False(texture.IsStripped);
        Assert.Equal(-1, texture.ScriptTypeIndex);
        Assert.Null(texture.ScriptId);
        Assert.Equal(16, texture.OldTypeHash!.Length);

        Assert.Equal(ClassMonoBehaviour, mono.ClassId);
        Assert.Equal(version >= 16, mono.IsStripped);
        Assert.Equal(version >= 17 ? ScriptIndex : -1, mono.ScriptTypeIndex);
        Assert.NotNull(mono.ScriptId);
        Assert.Equal(16, mono.ScriptId!.Length);
        Assert.NotNull(mono.Tree);
        Assert.Equal(new[] { "Base", "int" }, mono.Tree!.Nodes.Select(n => n.Type).Distinct().ToArray());
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(4u)]
    [InlineData(23u)]
    public void RejectsVersionsOutsideSupportedRange(uint version)
    {
        byte[] bytes = SerializedFileBuilder.Build(SerializedSpec.Standard(Math.Max(version, 6u), false, true));
        // Patch the version field (bytes 8..11, big-endian) to the unsupported value.
        bytes[8] = (byte)(version >> 24);
        bytes[9] = (byte)(version >> 16);
        bytes[10] = (byte)(version >> 8);
        bytes[11] = (byte)version;

        Assert.Throws<NotSupportedException>(() => SerializedFile.Parse(bytes, "bad"));
    }

    [Fact]
    public void RejectsBufferShorterThanHeader()
    {
        Assert.Throws<InvalidDataException>(() => SerializedFile.Parse(new byte[10], "short"));
    }

    [Fact]
    public void RejectsTruncatedFile()
    {
        byte[] bytes = SerializedFileBuilder.Build(SerializedSpec.Standard(15, bigEndian: true, trees: true));
        byte[] truncated = bytes.AsSpan(0, bytes.Length - 4).ToArray();

        Assert.Throws<InvalidDataException>(() => SerializedFile.Parse(truncated, "truncated"));
    }

    [Fact]
    public void RejectsObjectReferencingMissingType()
    {
        SerializedSpec spec = SerializedSpec.Standard(17, bigEndian: false, trees: true);
        spec.Objects[1] = spec.Objects[1] with { TypeIndex = 9 };
        byte[] bytes = SerializedFileBuilder.Build(spec);

        Assert.Throws<InvalidDataException>(() => SerializedFile.Parse(bytes, "missing-type"));
    }

    [Fact]
    public void GetObjectBytesReturnsSliceOfFileBuffer()
    {
        SerializedSpec spec = SerializedSpec.Standard(15, bigEndian: true, trees: false);
        byte[] bytes = SerializedFileBuilder.Build(spec);
        SerializedFile file = SerializedFile.Parse(bytes, "slice");

        ObjectInfo o = file.Objects[2];
        ReadOnlyMemory<byte> slice = file.GetObjectBytes(o);

        Assert.Equal(4, slice.Length);
        Assert.Equal(spec.Objects[2].Data, slice.ToArray());
    }

    [Fact]
    public void ReadObjectWithoutTreeThrowsNotSupported()
    {
        byte[] bytes = SerializedFileBuilder.Build(SerializedSpec.Standard(17, bigEndian: false, trees: false));
        SerializedFile file = SerializedFile.Parse(bytes, "no-tree");

        Assert.Null(file.Types[0].Tree);
        Assert.Throws<NotSupportedException>(() => file.ReadObject(file.Objects[0]));
    }

    // Unity 2.x layout (format 5 and 7 samples): the metadata starts at fileSize - metadataSize with the
    // endianness byte, and the type count follows it directly (no unityVersion or targetPlatform).
    [Theory]
    [InlineData(5u, true)]
    [InlineData(5u, false)]
    [InlineData(7u, true)]
    [InlineData(7u, false)]
    public void Unity2MetadataHasNoVersionStringAndCountFollowsEndiannessByte(uint version, bool bigEndian)
    {
        SerializedSpec spec = SerializedSpec.Standard(version, bigEndian, trees: true);
        byte[] bytes = SerializedFileBuilder.Build(spec);

        int metadataSize = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(0, 4));
        int metaStart = bytes.Length - metadataSize;
        Assert.Equal(bigEndian ? 1 : 0, bytes[metaStart]);

        int countOffset = metaStart + 1;
        int count = bigEndian
            ? (bytes[countOffset] << 24) | (bytes[countOffset + 1] << 16) | (bytes[countOffset + 2] << 8) | bytes[countOffset + 3]
            : BitConverter.ToInt32(bytes, countOffset);
        Assert.Equal(spec.Types.Count, count);

        SerializedFile file = SerializedFile.Parse(bytes, "unity2");
        Assert.Equal(string.Empty, file.UnityVersion);
        Assert.Equal(0, file.TargetPlatform);
        Assert.Equal(spec.Objects.Count, file.Objects.Count);
        Assert.Equal(spec.UserInfo, file.UserInformation);
    }

    [Fact]
    public void Version8StillCarriesUnityVersionString()
    {
        byte[] bytes = SerializedFileBuilder.Build(SerializedSpec.Standard(8, bigEndian: true, trees: true));
        SerializedFile file = SerializedFile.Parse(bytes, "v8");

        Assert.Equal("2020.3.0f1", file.UnityVersion);
        Assert.Equal(19, file.TargetPlatform);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void Version7_ParsesBothWithoutAndWithVersionString(bool includeVersionString, bool bigEndian)
    {
        SerializedSpec baseSpec = SerializedSpec.Standard(7, bigEndian, trees: true);
        SerializedSpec spec = includeVersionString
            ? new SerializedSpec
            {
                Version = baseSpec.Version,
                BigEndian = baseSpec.BigEndian,
                EnableTypeTree = baseSpec.EnableTypeTree,
                UnityVersion = "3.0.0f5",
                ForceVersionString = true,
                TargetPlatform = baseSpec.TargetPlatform,
                UserInfo = baseSpec.UserInfo,
                Types = baseSpec.Types,
                Objects = baseSpec.Objects,
                Externals = baseSpec.Externals,
            }
            : baseSpec;

        byte[] bytes = SerializedFileBuilder.Build(spec);
        SerializedFile file = SerializedFile.Parse(bytes, "v7");

        Assert.Equal(includeVersionString ? "3.0.0f5" : string.Empty, file.UnityVersion);
        Assert.Equal(0, file.TargetPlatform);
        Assert.Equal(spec.Objects.Count, file.Objects.Count);
        Assert.Equal(spec.UserInfo, file.UserInformation);
    }
}

/// <summary>Description of a synthetic SerializedFile. Every object's payload is one int32 (m_Value).</summary>
internal sealed class SerializedSpec
{
    public const int ClassTexture2D = 28;
    public const int ClassMonoBehaviour = 114;
    public const int ScriptIndex = 3;

    public uint Version { get; init; }
    public bool BigEndian { get; init; }
    public bool EnableTypeTree { get; init; }
    public string UnityVersion { get; init; } = "2020.3.0f1";
    public bool ForceVersionString { get; init; }
    public int TargetPlatform { get; init; } = 19;
    public string UserInfo { get; init; } = "test user info";
    public List<TypeSpec> Types { get; init; } = new();
    public List<ObjectSpec> Objects { get; init; } = new();
    public List<ExternalSpec> Externals { get; init; } = new();

    public sealed record TypeSpec(int ClassId, bool Stripped, short ScriptIndex);

    public sealed record ObjectSpec(long PathId, int TypeIndex, byte[] Data, int IntValue)
    {
        public static ObjectSpec Make(long pathId, int typeIndex, int value, bool bigEndian) =>
            new(pathId, typeIndex, Int32Bytes(value, bigEndian), value);

        private static byte[] Int32Bytes(int value, bool bigEndian)
        {
            byte[] b = BitConverter.GetBytes(value);
            if (BitConverter.IsLittleEndian == bigEndian)
            {
                Array.Reverse(b);
            }

            return b;
        }
    }

    public sealed record ExternalSpec(string TempEmpty, Guid Guid, int Type, string PathName);

    /// <summary>Standard fixture: a Texture2D (no script) and a stripped MonoBehaviour, three objects.</summary>
    public static SerializedSpec Standard(uint version, bool bigEndian, bool trees)
    {
        // Path ids are 64-bit from v14 on; keep them small for older versions where they are 32-bit.
        long Pid(int i) => version >= 14 ? (1L << 33) + i : 10 + i;

        return new SerializedSpec
        {
            Version = version,
            BigEndian = bigEndian,
            EnableTypeTree = trees,
            Types =
            {
                new TypeSpec(ClassTexture2D, Stripped: false, ScriptIndex: -1),
                new TypeSpec(ClassMonoBehaviour, Stripped: true, ScriptIndex: ScriptIndex),
            },
            Objects =
            {
                ObjectSpec.Make(Pid(0), 0, 1111, bigEndian),
                ObjectSpec.Make(Pid(1), 1, 2222, bigEndian),
                ObjectSpec.Make(Pid(2), 0, -3333, bigEndian),
            },
            Externals =
            {
                new ExternalSpec(string.Empty, new Guid("11111111-2222-3333-4444-555555555555"), 0,
                    "library/unity default resources"),
            },
        };
    }
}

/// <summary>
/// Writes SerializedFile bytes for a <see cref="SerializedSpec"/>. Uses the same layout assumptions as the parser.
/// Tree content is always: root "Base" (struct) with one child "int m_Value" (4 bytes).
/// </summary>
internal static class SerializedFileBuilder
{
    private const int ClassMonoBehaviour = SerializedSpec.ClassMonoBehaviour;
    private const string TreeStrings = "Base\0int\0m_Value\0"; // offsets: Base=0, int=5, m_Value=9

    public static byte[] Build(SerializedSpec spec)
    {
        uint v = spec.Version;
        bool be = spec.BigEndian;
        bool treeFlag = v >= 13 ? spec.EnableTypeTree : true;

        // Object data is laid out back to back; byteStart is relative to dataOffset.
        var starts = new long[spec.Objects.Count];
        long running = 0;
        for (int i = 0; i < spec.Objects.Count; i++)
        {
            starts[i] = running;
            running += spec.Objects[i].Data.Length;
        }

        if (v < 9)
        {
            return BuildPreV9(spec, starts, treeFlag, be);
        }

        var f = new Sink(be);
        // Header prefix: first four fields are always big-endian.
        f.Num(0, 4, bigEndian: true); // metadataSize (patched)
        f.Num(0, 4, bigEndian: true); // fileSize (patched)
        f.Num(v, 4, bigEndian: true);
        f.Num(0, 4, bigEndian: true); // dataOffset (patched)
        f.U8(be ? 1 : 0);
        f.U8(0);
        f.U8(0);
        f.U8(0);
        if (v >= 22)
        {
            f.Num(0, 4, be); // metadataSize (u32)  - patched
            f.Num(0, 8, be); // fileSize (i64)     - patched
            f.Num(0, 8, be); // dataOffset (i64)   - patched
            f.Num(0, 8, be); // reserved
        }

        int metaStart = f.Position;
        WriteMetadata(f, spec, starts, treeFlag);
        int metaSize = f.Position - metaStart;

        f.Align(16);
        long dataOffset = f.Position;
        foreach (SerializedSpec.ObjectSpec o in spec.Objects)
        {
            f.Bytes(o.Data);
        }

        long fileSize = f.Position;
        if (v >= 22)
        {
            f.Patch(20, metaSize, 4, be);
            f.Patch(24, fileSize, 8, be);
            f.Patch(32, dataOffset, 8, be);
        }
        else
        {
            f.Patch(0, metaSize, 4, bigEndian: true);
            f.Patch(4, fileSize, 4, bigEndian: true);
            f.Patch(12, dataOffset, 4, bigEndian: true);
        }

        return f.ToArray();
    }

    /// <summary>
    /// Pre-v9 layout, as in the 2.x samples: 16-byte header with dataOffset 0, object data starting at
    /// file offset 16 (byteStart values are absolute), then metadata (endianness byte first) at the end.
    /// </summary>
    private static byte[] BuildPreV9(SerializedSpec spec, long[] starts, bool treeFlag, bool be)
    {
        const int dataStart = 16;
        long[] absoluteStarts = starts.Select(s => s + dataStart).ToArray();

        var meta = new Sink(be);
        meta.U8(be ? 1 : 0);
        WriteMetadata(meta, spec, absoluteStarts, treeFlag);
        byte[] metaBytes = meta.ToArray();

        long dataLength = spec.Objects.Sum(o => (long)o.Data.Length);
        long fileSize = dataStart + dataLength + metaBytes.Length;

        var f = new Sink(be);
        f.Num(metaBytes.Length, 4, bigEndian: true);
        f.Num(fileSize, 4, bigEndian: true);
        f.Num(spec.Version, 4, bigEndian: true);
        f.Num(0, 4, bigEndian: true); // dataOffset is 0 in the 2.x samples
        foreach (SerializedSpec.ObjectSpec o in spec.Objects)
        {
            f.Bytes(o.Data);
        }

        f.Bytes(metaBytes);
        return f.ToArray();
    }

    private static void WriteMetadata(Sink m, SerializedSpec spec, long[] starts, bool treeFlag)
    {
        uint v = spec.Version;

        if (v >= 8 || spec.ForceVersionString)
        {
            m.CString(spec.UnityVersion);
        }

        if (v >= 8)
        {
            m.Num(spec.TargetPlatform, 4);
        }

        if (v >= 13)
        {
            m.U8(treeFlag ? 1 : 0);
        }

        m.Num(spec.Types.Count, 4);
        foreach (SerializedSpec.TypeSpec t in spec.Types)
        {
            if (v >= 13)
            {
                m.Num(t.ClassId, 4);
                if (v >= 16)
                {
                    m.U8(t.Stripped ? 1 : 0);
                }

                if (v >= 17)
                {
                    m.Num(t.ScriptIndex, 2);
                }

                if (t.ClassId < 0 || t.ClassId == ClassMonoBehaviour)
                {
                    m.Bytes(Hash16(0xA0 + t.ClassId));
                }

                m.Bytes(Hash16(0xB0 + t.ClassId));
                if (treeFlag)
                {
                    WriteBlobTree(m, v);
                }
            }
            else
            {
                m.Num(t.ClassId, 4);
                if (treeFlag)
                {
                    WriteLegacyTree(m);
                }
            }
        }

        if (v >= 7 && v < 14)
        {
            m.Num(0, 4); // bigIdEnabled
        }

        m.Num(spec.Objects.Count, 4);
        for (int i = 0; i < spec.Objects.Count; i++)
        {
            SerializedSpec.ObjectSpec o = spec.Objects[i];
            if (v >= 14)
            {
                m.Align(4);
            }

            if (v >= 14)
            {
                m.Num(o.PathId, 8);
            }
            else
            {
                m.Num(o.PathId, 4);
            }

            if (v >= 22)
            {
                m.Num(starts[i], 8);
            }
            else
            {
                m.Num(starts[i], 4);
            }

            m.Num(o.Data.Length, 4);
            m.Num(o.TypeIndex, 4);
            int classId = o.TypeIndex >= 0 && o.TypeIndex < spec.Types.Count ? spec.Types[o.TypeIndex].ClassId : 0;
            if (v < 16)
            {
                m.Num(classId, 2);
            }

            if (v < 11)
            {
                m.Num(0, 2); // isDestroyed
            }

            if (v >= 11 && v < 16)
            {
                m.Num(-1, 2); // scriptTypeIndex
            }

            if (v >= 15 && v <= 16)
            {
                m.U8(0); // stripped
            }
        }

        if (v >= 11)
        {
            m.Num(0, 4); // script types count
        }

        m.Num(spec.Externals.Count, 4);
        foreach (SerializedSpec.ExternalSpec e in spec.Externals)
        {
            if (v >= 6)
            {
                m.CString(e.TempEmpty);
            }

            m.Bytes(e.Guid.ToByteArray());
            m.Num(e.Type, 4);
            m.CString(e.PathName);
        }

        if (v >= 20)
        {
            m.Num(0, 4); // ref types count
        }

        if (v >= 5)
        {
            m.CString(spec.UserInfo);
        }
    }

    /// <summary>Legacy recursive tree: Base { int m_Value }.</summary>
    private static void WriteLegacyTree(Sink m)
    {
        m.CString("Base");
        m.CString("Base");
        m.Num(-1, 4); // byteSize
        m.Num(0, 4);  // index
        m.Num(0, 4);  // isArray
        m.Num(1, 4);  // version
        m.Num(0, 4);  // metaFlag
        m.Num(1, 4);  // childCount

        m.CString("int");
        m.CString("m_Value");
        m.Num(4, 4);
        m.Num(1, 4);
        m.Num(0, 4);
        m.Num(1, 4);
        m.Num(0, 4);
        m.Num(0, 4);
    }

    /// <summary>Blob tree (v13+): nodeCount, stringBufferSize, node records, string buffer.</summary>
    private static void WriteBlobTree(Sink m, uint v)
    {
        byte[] strings = Encoding.UTF8.GetBytes(TreeStrings);
        m.Num(2, 4);
        m.Num(strings.Length, 4);

        WriteBlobNode(m, v, version: 1, level: 0, typeOff: 0, nameOff: 0, byteSize: -1, index: 0);
        WriteBlobNode(m, v, version: 1, level: 1, typeOff: 5, nameOff: 9, byteSize: 4, index: 1);

        m.Bytes(strings);
    }

    private static void WriteBlobNode(Sink m, uint v, int version, int level, uint typeOff, uint nameOff, int byteSize, int index)
    {
        m.Num(version, 2);
        m.U8(level);
        m.U8(0);            // typeFlags
        m.Num(typeOff, 4);
        m.Num(nameOff, 4);
        m.Num(byteSize, 4);
        m.Num(index, 4);
        m.Num(0, 4);        // metaFlag
        if (v >= 19)
        {
            m.Num(0, 8);    // refTypeHash
        }
    }

    private static byte[] Hash16(int seed)
    {
        var b = new byte[16];
        for (int i = 0; i < b.Length; i++)
        {
            b[i] = (byte)(seed * 31 + i * 7);
        }

        return b;
    }

    /// <summary>Growable byte sink with explicit endianness for multi-byte writes.</summary>
    private sealed class Sink
    {
        private readonly List<byte> _bytes = new();
        private readonly bool _be;

        public Sink(bool bigEndian)
        {
            _be = bigEndian;
        }

        public int Position => _bytes.Count;

        public void U8(int value) => _bytes.Add((byte)value);

        public void Num(long value, int size) => Num(value, size, _be);

        public void Num(long value, int size, bool bigEndian)
        {
            for (int i = 0; i < size; i++)
            {
                int shift = bigEndian ? (size - 1 - i) * 8 : i * 8;
                _bytes.Add((byte)((ulong)value >> shift));
            }
        }

        public void Bytes(byte[] data) => _bytes.AddRange(data);

        public void CString(string s)
        {
            _bytes.AddRange(Encoding.UTF8.GetBytes(s));
            _bytes.Add(0);
        }

        public void Align(int alignment)
        {
            while (_bytes.Count % alignment != 0)
            {
                _bytes.Add(0);
            }
        }

        public void Patch(int position, long value, int size, bool bigEndian)
        {
            for (int i = 0; i < size; i++)
            {
                int shift = bigEndian ? (size - 1 - i) * 8 : i * 8;
                _bytes[position + i] = (byte)((ulong)value >> shift);
            }
        }

        public byte[] ToArray() => _bytes.ToArray();
    }
}
