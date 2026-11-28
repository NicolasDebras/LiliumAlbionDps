using AlbionDpsMeter.Core.Photon;
using static AlbionDpsMeter.Core.Tests.PhotonBuilder;

namespace AlbionDpsMeter.Core.Tests;

public class PhotonPacketParserTests
{
    private static readonly Dictionary<byte, object?> Params = new() { [0] = 12L, [2] = -150.5f, [252] = (short)6 };

    private static (PhotonPacketParser Parser, RecordingListener Listener) Create()
    {
        var listener = new RecordingListener();
        return (new PhotonPacketParser(listener), listener);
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
    public void Command_longer_than_packet_stops_parsing()
    {
        var (parser, listener) = Create();
        var packet = Packet(Reliable(EventMessage(1, Params)));
        parser.ReceivePacket(packet[..^1]);
        Assert.Empty(listener.Events);
        Assert.Equal(1, parser.MalformedCount);
    }
}
