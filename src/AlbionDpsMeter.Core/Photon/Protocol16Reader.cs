using System.Buffers.Binary;
using System.Text;

namespace AlbionDpsMeter.Core.Photon;

/// <summary>
/// Lecteur du format de sérialisation Photon « Protocol16 » (gros-boutiste).
/// Chaque valeur est précédée d'un octet de type ; les tableaux typés ('y') n'en répètent pas pour leurs éléments.
/// </summary>
public ref struct Protocol16Reader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _pos;

    public Protocol16Reader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _pos = 0;
    }

    public int Position => _pos;
    public int Remaining => _data.Length - _pos;

    public byte ReadByte()
    {
        Ensure(1);
        return _data[_pos++];
    }

    public short ReadInt16()
    {
        Ensure(2);
        var v = BinaryPrimitives.ReadInt16BigEndian(_data[_pos..]);
        _pos += 2;
        return v;
    }

    public int ReadInt32()
    {
        Ensure(4);
        var v = BinaryPrimitives.ReadInt32BigEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    public long ReadInt64()
    {
        Ensure(8);
        var v = BinaryPrimitives.ReadInt64BigEndian(_data[_pos..]);
        _pos += 8;
        return v;
    }

    public float ReadSingle() => BitConverter.Int32BitsToSingle(ReadInt32());

    public double ReadDouble() => BitConverter.Int64BitsToDouble(ReadInt64());

    public string ReadString()
    {
        var length = ReadInt16();
        if (length < 0) throw new FormatException("Longueur de chaîne négative.");
        Ensure(length);
        var s = Encoding.UTF8.GetString(_data.Slice(_pos, length));
        _pos += length;
        return s;
    }

    public byte[] ReadBytes(int count)
    {
        if (count < 0) throw new FormatException("Longueur négative.");
        Ensure(count);
        var bytes = _data.Slice(_pos, count).ToArray();
        _pos += count;
        return bytes;
    }

    /// <summary>Lit une table de paramètres : nombre (int16) puis paires (clé octet, valeur typée).</summary>
    public Dictionary<byte, object?> ReadParameterTable()
    {
        var count = ReadInt16();
        var table = new Dictionary<byte, object?>(Math.Max(count, (short)0));
        for (var i = 0; i < count; i++)
        {
            var key = ReadByte();
            table[key] = ReadValue(ReadByte());
        }
        return table;
    }

    public object? ReadValue(byte type) => type switch
    {
        0 or (byte)'*' => null,
        (byte)'b' => ReadByte(),
        (byte)'o' => ReadByte() != 0,
        (byte)'k' => ReadInt16(),
        (byte)'i' => ReadInt32(),
        (byte)'l' => ReadInt64(),
        (byte)'f' => ReadSingle(),
        (byte)'d' => ReadDouble(),
        (byte)'s' => ReadString(),
        (byte)'x' => ReadBytes(ReadInt32()),
        (byte)'n' => ReadIntArray(),
        (byte)'a' => ReadStringArray(),
        (byte)'y' => ReadTypedArray(),
        (byte)'z' => ReadObjectArray(),
        (byte)'h' => ReadHashtable(),
        (byte)'D' => ReadDictionary(),
        (byte)'e' => new PhotonEvent(ReadByte(), ReadParameterTable()),
        (byte)'p' => new PhotonRequest(ReadByte(), ReadParameterTable()),
        (byte)'q' => ReadResponseBody(),
        (byte)'c' => ReadCustom(),
        _ => throw new FormatException($"Type Protocol16 inconnu : 0x{type:X2}."),
    };

    /// <summary>Corps d'une réponse : code, code retour, message de debug typé, table de paramètres.</summary>
    public PhotonResponse ReadResponseBody()
    {
        var code = ReadByte();
        var returnCode = ReadInt16();
        var debug = ReadValue(ReadByte()) as string;
        return new PhotonResponse(code, returnCode, debug, ReadParameterTable());
    }

    private int[] ReadIntArray()
    {
        var count = ReadInt32();
        if (count < 0) throw new FormatException("Longueur négative.");
        var arr = new int[count];
        for (var i = 0; i < count; i++) arr[i] = ReadInt32();
        return arr;
    }

    private string[] ReadStringArray()
    {
        var count = ReadInt16();
        var arr = new string[Math.Max(count, (short)0)];
        for (var i = 0; i < arr.Length; i++) arr[i] = ReadString();
        return arr;
    }

    private Array ReadTypedArray()
    {
        var count = ReadInt16();
        if (count < 0) throw new FormatException("Longueur négative.");
        var elementType = ReadByte();
        switch (elementType)
        {
            case (byte)'b': return ReadBytes(count);
            case (byte)'o': { var a = new bool[count]; for (var i = 0; i < count; i++) a[i] = ReadByte() != 0; return a; }
            case (byte)'k': { var a = new short[count]; for (var i = 0; i < count; i++) a[i] = ReadInt16(); return a; }
            case (byte)'i': { var a = new int[count]; for (var i = 0; i < count; i++) a[i] = ReadInt32(); return a; }
            case (byte)'l': { var a = new long[count]; for (var i = 0; i < count; i++) a[i] = ReadInt64(); return a; }
            case (byte)'f': { var a = new float[count]; for (var i = 0; i < count; i++) a[i] = ReadSingle(); return a; }
            case (byte)'d': { var a = new double[count]; for (var i = 0; i < count; i++) a[i] = ReadDouble(); return a; }
            case (byte)'s': { var a = new string[count]; for (var i = 0; i < count; i++) a[i] = ReadString(); return a; }
            default:
            {
                var a = new object?[count];
                for (var i = 0; i < count; i++) a[i] = ReadValue(elementType);
                return a;
            }
        }
    }

    private object?[] ReadObjectArray()
    {
        var count = ReadInt16();
        var arr = new object?[Math.Max(count, (short)0)];
        for (var i = 0; i < arr.Length; i++) arr[i] = ReadValue(ReadByte());
        return arr;
    }

    private Dictionary<object, object?> ReadHashtable()
    {
        var count = ReadInt16();
        var map = new Dictionary<object, object?>();
        for (var i = 0; i < count; i++)
        {
            var key = ReadValue(ReadByte());
            var value = ReadValue(ReadByte());
            if (key is not null) map[key] = value;
        }
        return map;
    }

    private Dictionary<object, object?> ReadDictionary()
    {
        var keyType = ReadByte();
        var valueType = ReadByte();
        var count = ReadInt16();
        var map = new Dictionary<object, object?>();
        for (var i = 0; i < count; i++)
        {
            var key = ReadValue(keyType is 0 or (byte)'*' ? ReadByte() : keyType);
            var value = ReadValue(valueType is 0 or (byte)'*' ? ReadByte() : valueType);
            if (key is not null) map[key] = value;
        }
        return map;
    }

    private byte[] ReadCustom()
    {
        ReadByte(); // code du type personnalisé
        return ReadBytes(ReadInt16());
    }

    private readonly void Ensure(int count)
    {
        if (count > _data.Length - _pos)
            throw new FormatException("Fin de données inattendue.");
    }
}
