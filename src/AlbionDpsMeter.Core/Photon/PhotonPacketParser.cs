using System.Buffers.Binary;

namespace AlbionDpsMeter.Core.Photon;

/// <summary>
/// Découpe un datagramme UDP Photon (en-tête de 12 octets puis commandes) et décode
/// les messages fiables, non fiables et fragmentés. Les paquets chiffrés ou malformés sont ignorés.
/// Une commande fiable renvoyée par le serveur (accusé de réception perdu) n'est traitée qu'une fois :
/// sinon ses dégâts seraient comptés deux fois.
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
    private readonly ReliableSequences _seen = new();

    /// <param name="protocol">Format de sérialisation des messages : Albion utilise Protocol18.</param>
    public PhotonPacketParser(IPhotonListener listener, PhotonProtocol protocol = PhotonProtocol.Protocol18)
    {
        _listener = listener;
        _protocol = protocol;
    }

    /// <summary>Nombre de paquets ou messages ignorés car illisibles (diagnostic).</summary>
    public int MalformedCount { get; private set; }

    public int PendingFragmentCount => _fragments.Count;

    /// <summary>Commandes fiables ignorées car déjà reçues (renvois du serveur).</summary>
    public int DuplicateCount { get; private set; }

    /// <param name="stream">
    /// Sens et connexion du paquet (ex. ports source et destination) : les numéros de séquence fiables sont propres
    /// à chaque sens, une requête du client et un événement du serveur peuvent porter le même.
    /// </param>
    public void ReceivePacket(ReadOnlySpan<byte> payload, int stream = 0)
    {
        if (payload.Length < PacketHeaderLength) return;

        var flags = payload[2];
        int commandCount = payload[3];
        var challenge = BinaryPrimitives.ReadInt32BigEndian(payload[8..]);
        var offset = PacketHeaderLength;
        if (flags == CrcEnabledFlag) offset += 4;

        for (var i = 0; i < commandCount; i++)
        {
            if (payload.Length - offset < CommandHeaderLength) { MalformedCount++; return; }

            var commandType = payload[offset];
            var channel = payload[offset + 1];
            var commandLength = BinaryPrimitives.ReadInt32BigEndian(payload[(offset + 4)..]);
            if (commandLength < CommandHeaderLength || commandLength > payload.Length - offset) { MalformedCount++; return; }
            var sequence = BinaryPrimitives.ReadInt32BigEndian(payload[(offset + 8)..]);

            var body = payload.Slice(offset + CommandHeaderLength, commandLength - CommandHeaderLength);
            offset += commandLength;

            if ((commandType is CommandSendReliable or CommandSendFragment) && !_seen.Add(stream, challenge, channel, sequence))
            {
                DuplicateCount++;
                continue;
            }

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

    /// <summary>
    /// Numéros de séquence fiables déjà vus, par sens, connexion (challenge, tiré à chaque connexion) et canal.
    /// Fenêtre bornée : un renvoi arrive bien avant que 4096 autres commandes soient passées.
    /// </summary>
    private sealed class ReliableSequences
    {
        private const int WindowSize = 4096;
        private const int MaxStreams = 32;

        private readonly Dictionary<(int Stream, int Challenge, byte Channel), Window> _windows = new();
        private long _uses;

        /// <summary>Faux si la séquence a déjà été vue sur ce flux.</summary>
        public bool Add(int stream, int challenge, byte channel, int sequence)
        {
            var key = (stream, challenge, channel);
            if (!_windows.TryGetValue(key, out var window))
            {
                if (_windows.Count >= MaxStreams) _windows.Remove(_windows.MinBy(kv => kv.Value.LastUse).Key);
                _windows[key] = window = new Window();
            }
            window.LastUse = ++_uses;
            if (!window.Seen.Add(sequence)) return false;
            window.Order.Enqueue(sequence);
            if (window.Order.Count > WindowSize) window.Seen.Remove(window.Order.Dequeue());
            return true;
        }

        private sealed class Window
        {
            public readonly HashSet<int> Seen = new();
            public readonly Queue<int> Order = new();
            public long LastUse;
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
