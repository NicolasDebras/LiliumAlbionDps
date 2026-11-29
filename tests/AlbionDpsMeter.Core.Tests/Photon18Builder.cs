using System.Buffers.Binary;
using System.Text;

namespace AlbionDpsMeter.Core.Tests;

/// <summary>
/// Fabrique des messages Photon Protocol18 (petit-boutiste, varints) pour les tests.
/// L'enveloppe UDP (commandes, fragments, en-tête) ne dépend pas du protocole : voir <see cref="PhotonBuilder"/>.
/// </summary>
internal static class Photon18Builder
{
    public static byte[] Value(object? value)
    {
        var w = new List<byte>();
        WriteTyped(w, value);
        return w.ToArray();
    }

    public static void WriteTyped(List<byte> w, object? value)
    {
        switch (value)
        {
            case null: w.Add(8); break;
            case byte b: w.Add(3); w.Add(b); break;
            case bool o: w.Add(o ? (byte)28 : (byte)27); break;
            case short s: w.Add(4); Int16(w, s); break;
            case int i: w.Add(9); VarUInt(w, (uint)((i << 1) ^ (i >> 31))); break;
            case long l: w.Add(10); VarUInt(w, (ulong)((l << 1) ^ (l >> 63))); break;
            case float f: w.Add(5); Single(w, f); break;
            case double d: w.Add(6); Span<byte> db = stackalloc byte[8]; BinaryPrimitives.WriteDoubleLittleEndian(db, d); w.AddRange(db.ToArray()); break;
            case string str: w.Add(7); String(w, str); break;
            case byte[] bytes: w.Add(67); VarUInt(w, (uint)bytes.Length); w.AddRange(bytes); break;
            case int[] ints: w.Add(73); VarUInt(w, (uint)ints.Length); foreach (var x in ints) VarUInt(w, (uint)((x << 1) ^ (x >> 31))); break;
            case long[] longs: w.Add(74); VarUInt(w, (uint)longs.Length); foreach (var x in longs) VarUInt(w, (ulong)((x << 1) ^ (x >> 63))); break;
            case short[] shorts: w.Add(68); VarUInt(w, (uint)shorts.Length); foreach (var x in shorts) Int16(w, x); break;
            case float[] floats: w.Add(69); VarUInt(w, (uint)floats.Length); foreach (var x in floats) Single(w, x); break;
            case string[] strs: w.Add(71); VarUInt(w, (uint)strs.Length); foreach (var x in strs) String(w, x); break;
            case object?[] objs: w.Add(23); VarUInt(w, (uint)objs.Length); foreach (var x in objs) WriteTyped(w, x); break;
            case Dictionary<object, object?> map:
                w.Add(21); VarUInt(w, (uint)map.Count);
                foreach (var (k, v) in map) { WriteTyped(w, k); WriteTyped(w, v); }
                break;
            default: throw new NotSupportedException(value.GetType().Name);
        }
    }

    public static void ParameterTable(List<byte> w, IReadOnlyDictionary<byte, object?> parameters)
    {
        w.Add((byte)parameters.Count);
        foreach (var (key, value) in parameters)
        {
            w.Add(key);
            WriteTyped(w, value);
        }
    }

    public static byte[] EventMessage(byte code, IReadOnlyDictionary<byte, object?> parameters, bool encrypted = false)
    {
        var w = new List<byte> { 0xF3, (byte)(encrypted ? 0x84 : 4), code };
        ParameterTable(w, parameters);
        return w.ToArray();
    }

    public static byte[] ResponseMessage(byte code, IReadOnlyDictionary<byte, object?> parameters, short returnCode = 0)
    {
        var w = new List<byte> { 0xF3, 3, code };
        Int16(w, returnCode);
        WriteTyped(w, null);
        ParameterTable(w, parameters);
        return w.ToArray();
    }

    public static byte[] RequestMessage(byte code, IReadOnlyDictionary<byte, object?> parameters)
    {
        var w = new List<byte> { 0xF3, 2, code };
        ParameterTable(w, parameters);
        return w.ToArray();
    }

    public static void VarUInt(List<byte> w, ulong v)
    {
        while (v >= 0x80)
        {
            w.Add((byte)(v | 0x80));
            v >>= 7;
        }
        w.Add((byte)v);
    }

    private static void Int16(List<byte> w, short v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteInt16LittleEndian(b, v); w.AddRange(b.ToArray()); }
    private static void Single(List<byte> w, float v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteSingleLittleEndian(b, v); w.AddRange(b.ToArray()); }
    private static void String(List<byte> w, string s) { var bytes = Encoding.UTF8.GetBytes(s); VarUInt(w, (uint)bytes.Length); w.AddRange(bytes); }
}
