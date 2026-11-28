using System.Buffers.Binary;

namespace AlbionDpsMeter.Core.Photon;

/// <summary>
/// Découpe un datagramme UDP Photon (en-tête de 12 octets puis commandes) et décode
/// les messages fiables, non fiables et fragmentés. Les paquets chiffrés ou malformés sont ignorés.
/// Pas thread-safe : une instance par flux de capture.
/// </summary>
public sealed class PhotonPacketParser
{
    private const int PacketHeaderLength = 12;
    private const int CommandHeaderLength = 12;
    private const byte CrcEnabledFlag = 0xCC;

    private const byte CommandSendReliable = 6;
    private const byte CommandSendUnreliable = 7;
    private const byte CommandSendFragment = 8;

    private const byte MessageRequest = 2;
    private const byte MessageResponse = 3;
    private const byte MessageEvent = 4;
    private const byte MessageEncryptedFlag = 0x80;

    /// <summary>Au-delà, on jette les fragments les plus anciens (perte de paquets).</summary>
    private const int MaxPendingFragments = 64;

    private readonly IPhotonListener _listener;
    private readonly Dictionary<int, FragmentBuffer> _fragments = new();

    public PhotonPacketParser(IPhotonListener listener) => _listener = listener;

    /// <summary>Nombre de paquets ou messages ignorés car illisibles (diagnostic).</summary>
    public int MalformedCount { get; private set; }

    public int PendingFragmentCount => _fragments.Count;

    public void ReceivePacket(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < PacketHeaderLength) return;

        var flags = payload[2];
        int commandCount = payload[3];
        var offset = PacketHeaderLength;
        if (flags == CrcEnabledFlag) offset += 4;

        for (var i = 0; i < commandCount; i++)
        {
            if (payload.Length - offset < CommandHeaderLength) { MalformedCount++; return; }

            var commandType = payload[offset];
            var commandLength = BinaryPrimitives.ReadInt32BigEndian(payload[(offset + 4)..]);
            if (commandLength < CommandHeaderLength || commandLength > payload.Length - offset) { MalformedCount++; return; }

            var body = payload.Slice(offset + CommandHeaderLength, commandLength - CommandHeaderLength);
            offset += commandLength;

            switch (commandType)
            {
                case CommandSendReliable:
                    HandleMessage(body);
                    break;
                case CommandSendUnreliable:
                    if (body.Length >= 4) HandleMessage(body[4..]);
                    break;
                case CommandSendFragment:
                    HandleFragment(body);
                    break;
            }
        }
    }

    private void HandleFragment(ReadOnlySpan<byte> body)
    {
        if (body.Length < 20) { MalformedCount++; return; }

        var startSequence = BinaryPrimitives.ReadInt32BigEndian(body);
        var totalLength = BinaryPrimitives.ReadInt32BigEndian(body[12..]);
        var fragmentOffset = BinaryPrimitives.ReadInt32BigEndian(body[16..]);
        var data = body[20..];

        if (totalLength <= 0 || totalLength > 1 << 20 || fragmentOffset < 0 || fragmentOffset + data.Length > totalLength)
        {
            MalformedCount++;
            return;
        }

        if (!_fragments.TryGetValue(startSequence, out var buffer) || buffer.Data.Length != totalLength)
        {
            if (_fragments.Count >= MaxPendingFragments) _fragments.Remove(_fragments.Keys.Min());
            buffer = new FragmentBuffer(totalLength);
            _fragments[startSequence] = buffer;
        }

        if (buffer.Write(fragmentOffset, data))
        {
            _fragments.Remove(startSequence);
            HandleMessage(buffer.Data);
        }
    }

    private void HandleMessage(ReadOnlySpan<byte> body)
    {
        // body[0] = octet de signal (0xF3), body[1] = type de message.
        if (body.Length < 3) return;
        var messageType = body[1];
        if ((messageType & MessageEncryptedFlag) != 0) return;

        try
        {
            var reader = new Protocol16Reader(body[2..]);
            switch (messageType)
            {
                case MessageEvent:
                    _listener.OnEvent(new PhotonEvent(reader.ReadByte(), reader.ReadParameterTable()));
                    break;
                case MessageRequest:
                    _listener.OnRequest(new PhotonRequest(reader.ReadByte(), reader.ReadParameterTable()));
                    break;
                case MessageResponse:
                    _listener.OnResponse(reader.ReadResponseBody());
                    break;
            }
        }
        catch (FormatException)
        {
            MalformedCount++;
        }
    }

    private sealed class FragmentBuffer(int totalLength)
    {
        private readonly HashSet<int> _offsets = new();
        private int _received;

        public byte[] Data { get; } = new byte[totalLength];

        /// <summary>Copie le fragment ; renvoie vrai quand le message est complet.</summary>
        public bool Write(int offset, ReadOnlySpan<byte> data)
        {
            if (_offsets.Add(offset))
            {
                data.CopyTo(Data.AsSpan(offset));
                _received += data.Length;
            }
            return _received >= Data.Length;
        }
    }
}
