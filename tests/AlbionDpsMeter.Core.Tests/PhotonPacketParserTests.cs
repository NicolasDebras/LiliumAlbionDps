using AlbionDpsMeter.Core.Photon;
using static AlbionDpsMeter.Core.Tests.PhotonBuilder;

namespace AlbionDpsMeter.Core.Tests;

public class PhotonPacketParserTests
{
    private static readonly Dictionary<byte, object?> Params = new() { [0] = 12L, [2] = -150.5f, [252] = (short)6 };

    private static (PhotonPacketParser Parser, RecordingListener Listener) Create()
    {
        var listener = new RecordingListener();
        return (new PhotonPacketParser(listener, PhotonProtocol.Protocol16), listener);
    }

    [Fact]
    public void Reliable_event_is_decoded()
    {
        var (parser, listener) = Create();
        parser.ReceivePacket(Packet(Reliable(EventMessage(1, Params))));

        var e = Assert.Single(listener.Events);
        Assert.Equal(1, e.Code);
        Assert.Equal(12L, e.Parameters[0]);
        Assert.Equal(-150.5f, e.Parameters[2]);
        Assert.Equal((short)6, e.Parameters[252]);
    }

    [Fact]
    public void Unreliable_event_skips_its_sequence_number()
    {
        var (parser, listener) = Create();
        parser.ReceivePacket(Packet(Unreliable(EventMessage(1, Params))));
        Assert.Single(listener.Events);
    }

    [Fact]
    public void Several_commands_in_one_packet()
    {
        var (parser, listener) = Create();
        parser.ReceivePacket(Packet(
            Reliable(EventMessage(1, Params)),
            Command(1, new byte[8]), // accusé de réception : ignoré
            Reliable(ResponseMessage(9, new Dictionary<byte, object?> { [0] = "ok" })),
            Reliable(RequestMessage(3, new Dictionary<byte, object?>()))));

        Assert.Single(listener.Events);
        Assert.Equal("ok", Assert.Single(listener.Responses).Parameters[0]);
        Assert.Single(listener.Requests);
    }

    [Fact]
    public void Crc_header_is_skipped()
    {
        var (parser, listener) = Create();
        parser.ReceivePacket(Packet(crc: true, Reliable(EventMessage(1, Params))));
        Assert.Single(listener.Events);
    }

    [Fact]
    public void Fragments_are_reassembled_in_any_order()
    {
        var (parser, listener) = Create();
        var big = new Dictionary<byte, object?> { [1] = new string('x', 500), [252] = (short)29 };
        var fragments = Fragments(EventMessage(1, big), 120);
        Assert.True(fragments.Count > 2);

        fragments.Reverse();
        foreach (var f in fragments.Take(fragments.Count - 1)) parser.ReceivePacket(Packet(f));
        Assert.Empty(listener.Events);
        Assert.Equal(1, parser.PendingFragmentCount);

        parser.ReceivePacket(Packet(fragments[^1]));
        var e = Assert.Single(listener.Events);
        Assert.Equal(new string('x', 500), e.Parameters[1]);
        Assert.Equal(0, parser.PendingFragmentCount);
    }

    [Fact]
    public void Duplicate_fragment_does_not_complete_message_early()
    {
        var (parser, listener) = Create();
        var fragments = Fragments(EventMessage(1, new Dictionary<byte, object?> { [1] = new string('y', 300) }), 100);
        parser.ReceivePacket(Packet(fragments[0]));
        parser.ReceivePacket(Packet(fragments[0]));
        parser.ReceivePacket(Packet(fragments[0]));
        parser.ReceivePacket(Packet(fragments[0]));
        Assert.Empty(listener.Events);
        foreach (var f in fragments.Skip(1)) parser.ReceivePacket(Packet(f));
        Assert.Single(listener.Events);
    }

    [Fact]
    public void Encrypted_messages_are_ignored()
    {
        var (parser, listener) = Create();
        parser.ReceivePacket(Packet(Reliable(EventMessage(1, Params, encrypted: true))));
        Assert.Empty(listener.Events);
    }

    [Fact]
    public void Garbage_never_throws()
    {
        var (parser, listener) = Create();
        var random = new Random(1234);
        for (var i = 0; i < 2000; i++)
        {
            var bytes = new byte[random.Next(0, 200)];
            random.NextBytes(bytes);
            parser.ReceivePacket(bytes);
        }

        // Un message valide passe toujours après du bruit.
        parser.ReceivePacket(Packet(Reliable(EventMessage(1, Params))));
        Assert.Contains(listener.Events, e => e.Parameters.TryGetValue(0, out var v) && Equals(v, 12L));
    }

    [Fact]
    public void Truncated_message_counts_as_malformed()
    {
        var (parser, listener) = Create();
        var message = EventMessage(1, Params);
        parser.ReceivePacket(Packet(Reliable(message[..^3])));
        Assert.Empty(listener.Events);
        Assert.Equal(1, parser.MalformedCount);
    }

    [Fact]
    public void Resent_reliable_command_is_handled_once()
    {
        // Accusé de réception perdu : le serveur renvoie la même commande, la capture la voit deux fois.
        var (parser, listener) = Create();
        var packet = Packet(Reliable(EventMessage(1, Params), sequence: 500));
        parser.ReceivePacket(packet);
        parser.ReceivePacket(packet);

        Assert.Single(listener.Events);
        Assert.Equal(1, parser.DuplicateCount);
    }

    [Fact]
    public void Same_sequence_on_another_channel_direction_or_connection_is_kept()
    {
        var (parser, listener) = Create();
        parser.ReceivePacket(Packet(Reliable(EventMessage(1, Params), sequence: 7)));
        parser.ReceivePacket(Packet(Reliable(EventMessage(1, Params), sequence: 7, channel: 1)));
        parser.ReceivePacket(Packet(Reliable(EventMessage(1, Params), sequence: 7)), stream: 99); // autre sens
        parser.ReceivePacket(Packet(false, 1234, Reliable(EventMessage(1, Params), sequence: 7))); // nouvelle connexion

        Assert.Equal(4, listener.Events.Count);
        Assert.Equal(0, parser.DuplicateCount);
    }

    [Fact]
    public void Unreliable_commands_are_never_deduplicated()
    {
        var (parser, listener) = Create();
        var packet = Packet(Command(7, new byte[] { 0, 0, 0, 1 }.Concat(EventMessage(1, Params)).ToArray(), sequence: 3));
        parser.ReceivePacket(packet);
        parser.ReceivePacket(packet);
        Assert.Equal(2, listener.Events.Count);
    }

    [Fact]
    public void Command_longer_than_packet_stops_parsing()
    {
        var (parser, listener) = Create();
        var packet = Packet(Reliable(EventMessage(1, Params)));
        parser.ReceivePacket(packet[..^1]);
        Assert.Empty(listener.Events);
        Assert.Equal(1, parser.MalformedCount);
    }
}

/// <summary>Protocol18, le format actuel d'Albion : octets réels capturés en jeu + messages fabriqués.</summary>
public class PhotonPacketParserProtocol18Tests
{
    private static (PhotonPacketParser Parser, RecordingListener Listener) Create()
    {
        var listener = new RecordingListener();
        return (new PhotonPacketParser(listener), listener);
    }

    [Fact]
    public void Real_move_request_from_the_game_is_decoded()
    {
        // Client → serveur 5056 : requête Move (opération 22 dans le paramètre 253).
        var packet = Convert.FromHexString(
            "2BE000010002637113F4C01B060001040000004100000290F3020106000A9C8C85FEBFE2A6DF1101450267D4EFC0082BDB41" +
            "0205929C80420345024AA287C01161E7410405F7284C41FD041600");
        var (parser, listener) = Create();
        parser.ReceivePacket(packet);

        var request = Assert.Single(listener.Requests);
        Assert.Equal(1, request.Code);
        Assert.Equal((short)22, request.Parameters[253]);
        Assert.IsType<long>(request.Parameters[0]);
        Assert.Equal(2, Assert.IsType<float[]>(request.Parameters[1]).Length);
        Assert.IsType<float>(request.Parameters[2]);
        Assert.Equal(0, parser.MalformedCount);
    }

    [Fact]
    public void Real_unreliable_move_event_from_the_game_is_decoded()
    {
        // Serveur → client : événement Photon 3 (déplacement), id d'objet en Long2 et position en tableau d'octets.
        var packet = Convert.FromHexString(
            "00000001823A1FE813F4C01B07000000000000390000037F000004C8F30403020011530701431E038E0904008A4DDF0863" +
            "C100A0AC8A21C50A66661E4152A124A026A458C5");
        var (parser, listener) = Create();
        parser.ReceivePacket(packet);

        var e = Assert.Single(listener.Events);
        Assert.Equal(3, e.Code);
        Assert.Equal(1875L, e.Parameters[0]);
        Assert.Equal(30, Assert.IsType<byte[]>(e.Parameters[1]).Length);
        Assert.Equal(0, parser.MalformedCount);
    }

    [Fact]
    public void Built_messages_and_fragments_are_decoded()
    {
        var (parser, listener) = Create();
        var parameters = new Dictionary<byte, object?> { [0] = 12L, [2] = -150.5f, [252] = (short)6 };
        parser.ReceivePacket(PhotonBuilder.Packet(
            PhotonBuilder.Reliable(Photon18Builder.EventMessage(1, parameters)),
            PhotonBuilder.Unreliable(Photon18Builder.ResponseMessage(9, new Dictionary<byte, object?> { [0] = "ok" }))));

        var fragments = PhotonBuilder.Fragments(Photon18Builder.EventMessage(1, new Dictionary<byte, object?> { [1] = new string('x', 500) }), 120);
        foreach (var f in fragments) parser.ReceivePacket(PhotonBuilder.Packet(f));

        Assert.Equal(2, listener.Events.Count);
        Assert.Equal(-150.5f, listener.Events[0].Parameters[2]);
        Assert.Equal(new string('x', 500), listener.Events[1].Parameters[1]);
        Assert.Equal("ok", Assert.Single(listener.Responses).Parameters[0]);
    }

    [Fact]
    public void Garbage_never_throws()
    {
        var (parser, listener) = Create();
        var random = new Random(1234);
        for (var i = 0; i < 2000; i++)
        {
            var bytes = new byte[random.Next(0, 200)];
            random.NextBytes(bytes);
            parser.ReceivePacket(bytes);
        }

        parser.ReceivePacket(PhotonBuilder.Packet(PhotonBuilder.Reliable(Photon18Builder.EventMessage(1, new Dictionary<byte, object?> { [0] = 12L }))));
        Assert.Contains(listener.Events, e => e.Parameters.TryGetValue(0, out var v) && Equals(v, 12L));
    }
}
