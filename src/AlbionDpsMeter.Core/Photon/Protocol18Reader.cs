using System.Buffers.Binary;
using System.Text;

namespace AlbionDpsMeter.Core.Photon;

/// <summary>
/// Lecteur du format de sérialisation Photon « Protocol18 » (petit-boutiste), utilisé par Albion depuis qu'il a quitté Protocol16.
/// Longueurs et entiers en varint (7 bits par octet, zigzag pour les signés) ; la table de paramètres compte sur un octet.
/// Les entiers sont rendus en int ou long quelle que soit leur forme compacte (Int1, Int2, L1…).
/// </summary>
public ref struct Protocol18Reader
{
    private const byte Unknown = 0;
    private const byte Boolean = 2;
    private const byte Byte = 3;
    private const byte Short = 4;
    private const byte Float = 5;
    private const byte Double = 6;
    private const byte String = 7;
    private const byte Null = 8;
    private const byte CompressedInt = 9;
    private const byte CompressedLong = 10;
    private const byte Int1 = 11;
    private const byte Int1Negative = 12;
    private const byte Int2 = 13;
    private const byte Int2Negative = 14;
    private const byte Long1 = 15;
    private const byte Long1Negative = 16;
    private const byte Long2 = 17;
    private const byte Long2Negative = 18;
    private const byte Custom = 19;
    private const byte Dictionary = 20;
    private const byte Hashtable = 21;
    private const byte ObjectArray = 23;
    private const byte OperationRequest = 24;
    private const byte OperationResponse = 25;
    private const byte EventData = 26;
    private const byte BooleanFalse = 27;
    private const byte BooleanTrue = 28;
    private const byte ShortZero = 29;
    private const byte IntZero = 30;
    private const byte LongZero = 31;
    private const byte FloatZero = 32;
    private const byte DoubleZero = 33;
    private const byte ByteZero = 34;
    private const byte Array = 64;
    private const byte BooleanArray = 66;
    private const byte ByteArray = 67;
    private const byte ShortArray = 68;
    private const byte FloatArray = 69;
    private const byte DoubleArray = 70;
    private const byte StringArray = 71;
    private const byte CompressedIntArray = 73;
    private const byte CompressedLongArray = 74;
    private const byte CustomTypeArray = 83;
    private const byte DictionaryArray = 84;
    private const byte HashtableArray = 85;
    private const byte CustomTypeSlim = 128;

    /// <summary>Garde-fou contre des longueurs absurdes (paquet corrompu) avant toute allocation.</summary>
    private const int MaxCount = 1 << 20;

    private readonly ReadOnlySpan<byte> _data;
    private int _pos;
    private int _depth;

    public Protocol18Reader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _pos = 0;
        _depth = 0;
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
        var v = BinaryPrimitives.ReadInt16LittleEndian(_data[_pos..]);
        _pos += 2;
        return v;
    }

    public ushort ReadUInt16()
    {
        Ensure(2);
        var v = BinaryPrimitives.ReadUInt16LittleEndian(_data[_pos..]);
        _pos += 2;
        return v;
    }

    public float ReadSingle()
    {
        Ensure(4);
        var v = BinaryPrimitives.ReadSingleLittleEndian(_data[_pos..]);
        _pos += 4;
        return v;
    }

    public double ReadDouble()
    {
        Ensure(8);
        var v = BinaryPrimitives.ReadDoubleLittleEndian(_data[_pos..]);
        _pos += 8;
        return v;
    }

    public uint ReadCompressedUInt32()
    {
        uint value = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            var b = ReadByte();
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return value;
        }
        throw new FormatException("Varint 32 bits trop long.");
    }

    public ulong ReadCompressedUInt64()
    {
        ulong value = 0;
        for (var shift = 0; shift < 70; shift += 7)
        {
            var b = ReadByte();
            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return value;
        }
        throw new FormatException("Varint 64 bits trop long.");
    }

    public int ReadCompressedInt32()
    {
        var v = ReadCompressedUInt32();
        return (int)(v >> 1) ^ -(int)(v & 1);
    }

    public long ReadCompressedInt64()
    {
        var v = ReadCompressedUInt64();
        return (long)(v >> 1) ^ -(long)(v & 1);
    }

    public string ReadString()
    {
        var length = ReadCount();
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

    /// <summary>Lit une table de paramètres : nombre (octet) puis paires (clé octet, valeur typée).</summary>
    public Dictionary<byte, object?> ReadParameterTable()
    {
        int count = ReadByte();
        var table = new Dictionary<byte, object?>(count);
        for (var i = 0; i < count; i++)
        {
            var key = ReadByte();
            table[key] = ReadValue(ReadByte());
        }
        return table;
    }

    /// <summary>Corps d'une réponse : code, code retour, message de debug typé, table de paramètres.</summary>
    public PhotonResponse ReadResponseBody()
    {
        var code = ReadByte();
        var returnCode = ReadInt16();
        var debug = ReadValue(ReadByte()) as string;
        return new PhotonResponse(code, returnCode, debug, ReadParameterTable());
    }

    public object? ReadValue(byte type)
    {
        if (++_depth > 32) throw new FormatException("Imbrication trop profonde.");
        try
        {
            if (type >= CustomTypeSlim) return ReadCustomBody();
            return type switch
            {
                Unknown or Null => null,
                Boolean => ReadByte() != 0,
                Byte => ReadByte(),
                Short => ReadInt16(),
                Float => ReadSingle(),
                Double => ReadDouble(),
                String => ReadString(),
                CompressedInt => ReadCompressedInt32(),
                CompressedLong => ReadCompressedInt64(),
                Int1 => (int)ReadByte(),
                Int1Negative => -(int)ReadByte(),
                Int2 => (int)ReadUInt16(),
                Int2Negative => -(int)ReadUInt16(),
                Long1 => (long)ReadByte(),
                Long1Negative => -(long)ReadByte(),
                Long2 => (long)ReadUInt16(),
                Long2Negative => -(long)ReadUInt16(),
                Custom => ReadCustom(),
                Dictionary => ReadDictionary(),
                Hashtable => ReadHashtable(),
                ObjectArray or Array => ReadObjectArray(),
                OperationRequest => new PhotonRequest(ReadByte(), ReadParameterTable()),
                OperationResponse => ReadResponseBody(),
                EventData => new PhotonEvent(ReadByte(), ReadParameterTable()),
                BooleanFalse => false,
                BooleanTrue => true,
                ShortZero => (short)0,
                IntZero => 0,
                LongZero => 0L,
                FloatZero => 0f,
                DoubleZero => 0d,
                ByteZero => (byte)0,
                BooleanArray => ReadBooleanArray(),
                ByteArray => ReadBytes(ReadCount()),
                ShortArray => ReadArray(static (ref Protocol18Reader r) => r.ReadInt16()),
                FloatArray => ReadArray(static (ref Protocol18Reader r) => r.ReadSingle()),
                DoubleArray => ReadArray(static (ref Protocol18Reader r) => r.ReadDouble()),
                StringArray => ReadArray(static (ref Protocol18Reader r) => r.ReadString()),
                CompressedIntArray => ReadArray(static (ref Protocol18Reader r) => r.ReadCompressedInt32()),
                CompressedLongArray => ReadArray(static (ref Protocol18Reader r) => r.ReadCompressedInt64()),
                CustomTypeArray => ReadCustomArray(),
                DictionaryArray => ReadDictionaryArray(),
                HashtableArray => ReadHashtableArray(),
                _ => throw new FormatException($"Type Protocol18 inconnu : 0x{type:X2}."),
            };
        }
        finally
        {
            _depth--;
        }
    }

    private delegate T ElementReader<T>(ref Protocol18Reader reader);

    private T[] ReadArray<T>(ElementReader<T> read)
    {
        var count = ReadCount();
        var arr = new T[count];
        for (var i = 0; i < count; i++) arr[i] = read(ref this);
        return arr;
    }

    /// <summary>Booléens tassés 8 par octet, bit de poids faible en premier.</summary>
    private bool[] ReadBooleanArray()
    {
        var count = ReadCount(elementsPerByte: 8);
        var arr = new bool[count];
        byte current = 0;
        for (var i = 0; i < count; i++)
        {
            if (i % 8 == 0) current = ReadByte();
            arr[i] = (current & (1 << (i % 8))) != 0;
        }
        return arr;
    }

    private object?[] ReadObjectArray()
    {
        var count = ReadCount();
        var arr = new object?[count];
        for (var i = 0; i < count; i++) arr[i] = ReadValue(ReadByte());
        return arr;
    }

    private Dictionary<object, object?> ReadHashtable()
    {
        var count = ReadCount();
        var map = new Dictionary<object, object?>();
        for (var i = 0; i < count; i++)
        {
            var key = ReadValue(ReadByte());
            var value = ReadValue(ReadByte());
            if (key is not null) map[key] = value;
        }
        return map;
    }

    private object?[] ReadHashtableArray()
    {
        var count = ReadCount();
        var arr = new object?[count];
        for (var i = 0; i < count; i++) arr[i] = ReadHashtable();
        return arr;
    }

    private Dictionary<object, object?> ReadDictionary()
    {
        var (keyType, valueType) = ReadDictionaryTypes();
        return ReadDictionaryElements(keyType, valueType);
    }

    private object?[] ReadDictionaryArray()
    {
        var (keyType, valueType) = ReadDictionaryTypes();
        var count = ReadCount();
        var arr = new object?[count];
        for (var i = 0; i < count; i++) arr[i] = ReadDictionaryElements(keyType, valueType);
        return arr;
    }

    /// <summary>
    /// En-tête de dictionnaire : type des clés puis des valeurs (0 = chaque élément porte son type).
    /// Un type de valeur dictionnaire ou tableau est suivi de la description de son contenu, sans incidence sur la lecture.
    /// </summary>
    private (byte Key, byte Value) ReadDictionaryTypes()
    {
        var keyType = ReadByte();
        var valueType = ReadByte();
        if (valueType == Dictionary) ReadDictionaryTypes();
        else if (valueType == Array)
        {
            byte element;
            do element = ReadByte(); while (element == Array);
            valueType = Unknown; // les éléments portent alors leur propre type
        }
        return (keyType, valueType);
    }

    private Dictionary<object, object?> ReadDictionaryElements(byte keyType, byte valueType)
    {
        var count = ReadCount();
        var map = new Dictionary<object, object?>();
        for (var i = 0; i < count; i++)
        {
            var key = ReadValue(keyType == Unknown ? ReadByte() : keyType);
            var value = ReadValue(valueType == Unknown ? ReadByte() : valueType);
            if (key is not null) map[key] = value;
        }
        return map;
    }

    /// <summary>Type personnalisé : code du type puis octets bruts (sérialiseur propre à l'appli).</summary>
    private byte[] ReadCustom()
    {
        ReadByte();
        return ReadCustomBody();
    }

    private byte[] ReadCustomBody() => ReadBytes(ReadCount());

    private object?[] ReadCustomArray()
    {
        var count = ReadCount();
        ReadByte(); // code du type personnalisé, commun à tous les éléments
        var arr = new object?[count];
        for (var i = 0; i < count; i++) arr[i] = ReadCustomBody();
        return arr;
    }

    /// <summary>Longueur varint, rejetée si elle dépasse ce que les octets restants peuvent contenir.</summary>
    private int ReadCount(int elementsPerByte = 1)
    {
        var count = ReadCompressedUInt32();
        if (count > MaxCount || count > (ulong)Remaining * (ulong)elementsPerByte) throw new FormatException("Longueur incohérente.");
        return (int)count;
    }

    private readonly void Ensure(int count)
    {
        if (count > _data.Length - _pos)
            throw new FormatException("Fin de données inattendue.");
    }
}
