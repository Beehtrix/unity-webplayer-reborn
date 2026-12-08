#nullable enable

using System.Globalization;
using System.Text;
using Uwp.Formats.Serialized;

namespace Uwp.Formats.Assets;

/// <summary>
/// Tolerant accessors over deserialized TypeTree values. Missing, null or mistyped fields
/// yield defaults instead of throwing, because field sets differ between Unity 2.x-5.x.
/// </summary>
internal static class Tt
{
    // ---- raw access -------------------------------------------------------

    public static object? Raw(IDictionary<string, object?>? o, string name) =>
        o is not null && o.TryGetValue(name, out var v) ? v : null;

    public static TypeTreeObject? ObjField(IDictionary<string, object?>? o, string name) =>
        Raw(o, name) as TypeTreeObject;

    public static List<object?> ListField(IDictionary<string, object?>? o, string name) =>
        Raw(o, name) as List<object?> ?? new List<object?>();

    /// <summary>Typed field read with numeric conversion; returns <paramref name="fallback"/> on miss.</summary>
    public static T Get<T>(IDictionary<string, object?>? o, string name, T fallback = default!) =>
        Conv(Raw(o, name), fallback);

    public static T Conv<T>(object? v, T fallback)
    {
        if (v is null) return fallback;
        if (v is T t) return t;
        if (v is string || !IsScalar(typeof(T))) return fallback;
        try
        {
            // Truncate floating values toward zero (C-style) instead of Convert's banker's rounding.
            if (v is float or double && typeof(T) != typeof(float) && typeof(T) != typeof(double) && typeof(T) != typeof(bool))
                v = Math.Truncate(ToDouble(v));
            return (T)Convert.ChangeType(v, typeof(T), CultureInfo.InvariantCulture)!;
        }
        catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException or ArgumentException)
        {
            return fallback;
        }
    }

    private static bool IsScalar(Type t) =>
        t == typeof(int) || t == typeof(uint) || t == typeof(long) || t == typeof(ulong) ||
        t == typeof(short) || t == typeof(ushort) || t == typeof(byte) || t == typeof(sbyte) ||
        t == typeof(float) || t == typeof(double) || t == typeof(bool);

    // ---- scalar conversion -------------------------------------------------

    public static long ToLong(object? v)
    {
        switch (v)
        {
            case null:
            case string:
                return 0;
            case ulong u:
                return unchecked((long)u);
            case IConvertible c:
                try { return c.ToInt64(CultureInfo.InvariantCulture); }
                catch (OverflowException) { return 0; }
                catch (FormatException) { return 0; }
            default:
                return 0;
        }
    }

    public static double ToDouble(object? v)
    {
        switch (v)
        {
            case null:
            case string:
                return 0d;
            case ulong u:
                return u;
            case IConvertible c:
                try { return c.ToDouble(CultureInfo.InvariantCulture); }
                catch (FormatException) { return 0d; }
                catch (OverflowException) { return 0d; }
            default:
                return 0d;
        }
    }

    public static int Int(object? v) => unchecked((int)ToLong(v));
    public static long Long(object? v) => ToLong(v);
    public static float Float(object? v) => (float)ToDouble(v);
    public static bool Bool(object? v) => v switch
    {
        null => false,
        bool b => b,
        string => false,
        _ => ToLong(v) != 0 || ToDouble(v) != 0d,
    };

    public static string? Str(object? v) => v as string;

    // ---- arrays ------------------------------------------------------------

    /// <summary>Byte array from byte[] or a List of numeric values; empty otherwise.</summary>
    public static byte[] Bytes(object? v)
    {
        if (v is byte[] b) return b;
        if (v is List<object?> l)
        {
            var r = new byte[l.Count];
            for (int i = 0; i < r.Length; i++) r[i] = unchecked((byte)ToLong(l[i]));
            return r;
        }
        return Array.Empty<byte>();
    }

    public static byte[] BytesField(IDictionary<string, object?>? o, string name) => Bytes(Raw(o, name));

    public static int[] IntArray(object? v)
    {
        if (v is not List<object?> l) return Array.Empty<int>();
        var r = new int[l.Count];
        for (int i = 0; i < r.Length; i++) r[i] = Int(l[i]);
        return r;
    }

    public static List<string> StringList(object? v)
    {
        var r = new List<string>();
        if (v is List<object?> l)
            foreach (var item in l)
                if (item is string s) r.Add(s);
        return r;
    }

    /// <summary>Decodes a Vector3 list (array of Vector3 structs) or a flattened float list.</summary>
    public static List<Vector3> Vector3List(object? v)
    {
        var r = new List<Vector3>();
        if (v is not List<object?> l || l.Count == 0) return r;
        if (l[0] is IDictionary<string, object?>)
        {
            foreach (var item in l) r.Add(ReadVector3(item));
        }
        else
        {
            for (int i = 0; i + 2 < l.Count; i += 3)
                r.Add(new Vector3(Float(l[i]), Float(l[i + 1]), Float(l[i + 2])));
        }
        return r;
    }

    /// <summary>Decodes a Vector2 list (array of Vector2 structs) or a flattened float list.</summary>
    public static List<Vector2> Vector2List(object? v)
    {
        var r = new List<Vector2>();
        if (v is not List<object?> l || l.Count == 0) return r;
        if (l[0] is IDictionary<string, object?>)
        {
            foreach (var item in l) r.Add(ReadVector2(item));
        }
        else
        {
            for (int i = 0; i + 1 < l.Count; i += 2)
                r.Add(new Vector2(Float(l[i]), Float(l[i + 1])));
        }
        return r;
    }

    /// <summary>
    /// Enumerates a map. Accepts both shapes seen in the wild: a list of KeyValuePair&lt;object?,object?&gt;
    /// (contract form) and a list of pair structs with "first"/"second" fields (old TypeTree form).
    /// </summary>
    public static IEnumerable<KeyValuePair<object?, object?>> Map(object? v)
    {
        if (v is not List<object?> items) yield break;
        foreach (var item in items)
        {
            if (item is KeyValuePair<object?, object?> kv)
            {
                yield return kv;
            }
            else if (item is IDictionary<string, object?> d && d.ContainsKey("first"))
            {
                yield return new KeyValuePair<object?, object?>(
                    d["first"], d.TryGetValue("second", out var s) ? s : null);
            }
        }
    }

    // ---- structs -----------------------------------------------------------

    /// <summary>PPtr from a TypeTreeObject with m_FileID/m_PathID (or an already-decoded PPtr).</summary>
    public static PPtr ReadPPtr(object? v) => v switch
    {
        PPtr p => p,
        IDictionary<string, object?> d => new PPtr(Int(Raw(d, "m_FileID")), ToLong(Raw(d, "m_PathID"))),
        _ => default,
    };

    public static PPtr PPtrField(IDictionary<string, object?>? o, string name) => ReadPPtr(Raw(o, name));

    public static List<PPtr> PPtrList(IDictionary<string, object?>? o, string name)
    {
        var r = new List<PPtr>();
        foreach (var item in ListField(o, name)) r.Add(ReadPPtr(item));
        return r;
    }

    public static Vector2 ReadVector2(object? v) => v is IDictionary<string, object?> d
        ? new Vector2(Float(Raw(d, "x")), Float(Raw(d, "y")))
        : default;

    public static Vector3 ReadVector3(object? v) => v is IDictionary<string, object?> d
        ? new Vector3(Float(Raw(d, "x")), Float(Raw(d, "y")), Float(Raw(d, "z")))
        : default;

    public static Vector4 ReadVector4(object? v) => v is IDictionary<string, object?> d
        ? new Vector4(Float(Raw(d, "x")), Float(Raw(d, "y")), Float(Raw(d, "z")), Float(Raw(d, "w")))
        : default;

    public static Quaternion ReadQuaternion(object? v) => v is IDictionary<string, object?> d
        ? new Quaternion(Float(Raw(d, "x")), Float(Raw(d, "y")), Float(Raw(d, "z")), Float(Raw(d, "w")))
        : new Quaternion(0f, 0f, 0f, 1f);

    public static Color ReadColor(object? v) => v is IDictionary<string, object?> d
        ? new Color(Float(Raw(d, "r")), Float(Raw(d, "g")), Float(Raw(d, "b")), Float(Raw(d, "a")))
        : default;

    public static Rect ReadRect(object? v) => v is IDictionary<string, object?> d
        ? new Rect(Float(Raw(d, "x")), Float(Raw(d, "y")), Float(Raw(d, "width")), Float(Raw(d, "height")))
        : default;

    public static StreamInfo? ReadStreamInfo(object? v) => v is IDictionary<string, object?> d
        ? new StreamInfo(Str(Raw(d, "path")) ?? string.Empty, ToLong(Raw(d, "offset")), ToLong(Raw(d, "size")))
        : null;

    public static StreamedResource? ReadStreamedResource(object? v) => v is IDictionary<string, object?> d
        ? new StreamedResource(Str(Raw(d, "m_Source")) ?? string.Empty, ToLong(Raw(d, "m_Offset")), ToLong(Raw(d, "m_Size")))
        : null;

    /// <summary>Text from a string, or UTF-8 decoding of a byte payload; empty otherwise.</summary>
    public static string TextOf(object? v) => v switch
    {
        string s => s,
        byte[] b => Encoding.UTF8.GetString(b),
        List<object?> => Encoding.UTF8.GetString(Bytes(v)),
        _ => string.Empty,
    };
}
