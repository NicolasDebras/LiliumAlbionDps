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
    private readonly PhotonProtocol _protocol;
    private readonly Dictionary<int, FragmentBuffer> _fragments = new();

    /// <param name="protocol">Format de sérialisation des messages : Albion utilise Protocol18.</param>
    public PhotonPacketParser(IPhotonListener listener, PhotonProtocol protocol = PhotonProtocol.Protocol18)
    {
        _listener = listener;
        _protocol = protocol;
    }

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

        if (messageType is not (MessageEvent or MessageRequest or MessageResponse)) return;

        try
        {
            if (_protocol == PhotonProtocol.Protocol16) Dispatch16(messageType, new Protocol16Reader(body[2..]));
            else Dispatch18(messageType, new Protocol18Reader(body[2..]));
        }
        catch (FormatException)
        {
            MalformedCount++;
        }
    }

    // Deux copies : les lecteurs sont des ref struct, sans interface commune.
    private void Dispatch16(byte messageType, Protocol16Reader reader)
    {
        switch (messageType)
        {
            case MessageEvent: _listener.OnEvent(new PhotonEvent(reader.ReadByte(), reader.ReadParameterTable())); break;
            case MessageRequest: _listener.OnRequest(new PhotonRequest(reader.ReadByte(), reader.ReadParameterTable())); break;
            case MessageResponse: _listener.OnResponse(reader.ReadResponseBody()); break;
        }
    }

    private void Dispatch18(byte messageType, Protocol18Reader reader)
    {
        switch (messageType)
        {
            case MessageEvent: _listener.OnEvent(new PhotonEvent(reader.ReadByte(), reader.ReadParameterTable())); break;
            case MessageRequest: _listener.OnRequest(new PhotonRequest(reader.ReadByte(), reader.ReadParameterTable())); break;
            case MessageResponse: _listener.OnResponse(reader.ReadResponseBody()); break;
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
