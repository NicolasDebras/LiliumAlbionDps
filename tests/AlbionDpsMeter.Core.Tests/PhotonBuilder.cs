using System.Buffers.Binary;
using System.Text;

namespace AlbionDpsMeter.Core.Tests;

/// <summary>Fabrique des paquets Photon Protocol16 (gros-boutiste) pour les tests.</summary>
internal static class PhotonBuilder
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
            case null: w.Add((byte)'*'); break;
            case byte b: w.Add((byte)'b'); w.Add(b); break;
            case bool o: w.Add((byte)'o'); w.Add(o ? (byte)1 : (byte)0); break;
            case short s: w.Add((byte)'k'); Int16(w, s); break;
            case int i: w.Add((byte)'i'); Int32(w, i); break;
            case long l: w.Add((byte)'l'); Int64(w, l); break;
            case float f: w.Add((byte)'f'); Int32(w, BitConverter.SingleToInt32Bits(f)); break;
            case double d: w.Add((byte)'d'); Int64(w, BitConverter.DoubleToInt64Bits(d)); break;
            case string str: w.Add((byte)'s'); String(w, str); break;
            case byte[] bytes: w.Add((byte)'x'); Int32(w, bytes.Length); w.AddRange(bytes); break;
            case int[] ints: w.Add((byte)'n'); Int32(w, ints.Length); foreach (var x in ints) Int32(w, x); break;
            case string[] strs: w.Add((byte)'a'); Int16(w, (short)strs.Length); foreach (var x in strs) String(w, x); break;
            case float[] floats:
                w.Add((byte)'y'); Int16(w, (short)floats.Length); w.Add((byte)'f');
                foreach (var x in floats) Int32(w, BitConverter.SingleToInt32Bits(x));
                break;
            case long[] longs:
                w.Add((byte)'y'); Int16(w, (short)longs.Length); w.Add((byte)'l');
                foreach (var x in longs) Int64(w, x);
                break;
            case short[] shorts:
                w.Add((byte)'y'); Int16(w, (short)shorts.Length); w.Add((byte)'k');
                foreach (var x in shorts) Int16(w, x);
                break;
            case object?[] objs: w.Add((byte)'z'); Int16(w, (short)objs.Length); foreach (var x in objs) WriteTyped(w, x); break;
            case Dictionary<object, object?> map:
                w.Add((byte)'h'); Int16(w, (short)map.Count);
                foreach (var (k, v) in map) { WriteTyped(w, k); WriteTyped(w, v); }
                break;
            default: throw new NotSupportedException(value.GetType().Name);
        }
    }

    public static void ParameterTable(List<byte> w, IReadOnlyDictionary<byte, object?> parameters)
    {
        Int16(w, (short)parameters.Count);
        foreach (var (key, value) in parameters)
        {
            w.Add(key);
            WriteTyped(w, value);
        }
    }

    /// <summary>Message Photon (signal 0xF3 + type + corps).</summary>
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

    public static byte[] Reliable(byte[] message, int? sequence = null, byte channel = 0) => Command(6, message, sequence, channel);

    public static byte[] Unreliable(byte[] message)
    {
        var body = new List<byte> { 0, 0, 0, 1 }; // numéro de séquence non fiable
        body.AddRange(message);
        return Command(7, body.ToArray());
    }

    public static byte[] Fragment(int startSequence, int count, int number, int totalLength, int offset, ReadOnlySpan<byte> data)
    {
        var body = new List<byte>();
        Int32(body, startSequence);
        Int32(body, count);
        Int32(body, number);
        Int32(body, totalLength);
        Int32(body, offset);
        body.AddRange(data.ToArray());
        return Command(8, body.ToArray());
    }

    /// <summary>Découpe un message en fragments de <paramref name="size"/> octets.</summary>
    public static List<byte[]> Fragments(byte[] message, int size, int startSequence = 42)
    {
        var count = (message.Length + size - 1) / size;
        var result = new List<byte[]>();
        for (var i = 0; i < count; i++)
        {
            var offset = i * size;
            var length = Math.Min(size, message.Length - offset);
            result.Add(Fragment(startSequence, count, i, message.Length, offset, message.AsSpan(offset, length)));
        }
        return result;
    }

    private static int _sequence;

    /// <summary>Numéro de séquence fiable : un nouveau à chaque commande (le parseur ignore les renvois), sauf s'il est donné.</summary>
    public static byte[] Command(byte type, byte[] body, int? sequence = null, byte channel = 0)
    {
        var w = new List<byte> { type, channel, 0, 0 };
        Int32(w, 12 + body.Length);
        Int32(w, sequence ?? Interlocked.Increment(ref _sequence));
        w.AddRange(body);
        return w.ToArray();
    }

    public static byte[] Packet(bool crc = false, params byte[][] commands) => Packet(crc, 0, commands);

    public static byte[] Packet(bool crc, int challenge, params byte[][] commands)
    {
        var w = new List<byte> { 0, 1, crc ? (byte)0xCC : (byte)0, (byte)commands.Length };
        Int32(w, 0); // horodatage
        Int32(w, challenge);
        if (crc) Int32(w, 0);
        foreach (var c in commands) w.AddRange(c);
        return w.ToArray();
    }

    public static byte[] Packet(params byte[][] commands) => Packet(false, commands);

    private static void Int16(List<byte> w, short v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteInt16BigEndian(b, v); w.AddRange(b.ToArray()); }
    private static void Int32(List<byte> w, int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, v); w.AddRange(b.ToArray()); }
    private static void Int64(List<byte> w, long v) { Span<byte> b = stackalloc byte[8]; BinaryPrimitives.WriteInt64BigEndian(b, v); w.AddRange(b.ToArray()); }
    private static void String(List<byte> w, string s) { var bytes = Encoding.UTF8.GetBytes(s); Int16(w, (short)bytes.Length); w.AddRange(bytes); }
}

/// <summary>Enregistre les messages reçus.</summary>
internal sealed class RecordingListener : AlbionDpsMeter.Core.Photon.IPhotonListener
{
    public List<AlbionDpsMeter.Core.Photon.PhotonEvent> Events { get; } = new();
    public List<AlbionDpsMeter.Core.Photon.PhotonRequest> Requests { get; } = new();
    public List<AlbionDpsMeter.Core.Photon.PhotonResponse> Responses { get; } = new();

    public void OnEvent(AlbionDpsMeter.Core.Photon.PhotonEvent message) => Events.Add(message);
    public void OnRequest(AlbionDpsMeter.Core.Photon.PhotonRequest message) => Requests.Add(message);
    public void OnResponse(AlbionDpsMeter.Core.Photon.PhotonResponse message) => Responses.Add(message);
}
