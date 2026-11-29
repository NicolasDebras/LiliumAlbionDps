using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

/// <summary>Filtre « Mon groupe » : composition du groupe venue du jeu ou ajoutée à la main.</summary>
public class PartyTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);

    private readonly AlbionCodes _codes = new();
    private readonly DamageMeter _meter = new();
    private readonly AlbionMessageRouter _router;

    public PartyTests()
    {
        _router = new AlbionMessageRouter(_codes, _meter, () => T0);
        _meter.SetLocalPlayer(1, "Nico");
        _meter.RegisterPlayer(2, "Alice");
        _meter.RegisterPlayer(3, "Bob");
        _meter.RegisterPlayer(4, "Random");
    }

    private void Event(int code, Dictionary<byte, object?> p)
    {
        p[_codes.EventCodeParameter] = (short)code;
        _router.OnEvent(new PhotonEvent(1, p));
    }

    private static byte[] G(byte b) => Enumerable.Repeat(b, 16).ToArray();

    private void Fight()
    {
        _meter.RecordHealthChange(100, 1, -100, T0);
        _meter.RecordHealthChange(100, 2, -200, T0);
        _meter.RecordHealthChange(100, 3, -300, T0);
        _meter.RecordHealthChange(100, 4, -400, T0);
    }

    [Fact]
    public void Alone_the_party_is_just_me()
    {
        Fight();
        Assert.False(_meter.PartyDetected);
        var snap = _meter.Snapshot(partyOnly: true);
        Assert.Equal("Nico", Assert.Single(snap.Players).Name);
        Assert.Equal(1.0, snap.Players[0].DamageShare);
        Assert.Equal(4, _meter.Snapshot().Players.Count);
    }

    [Fact]
    public void Party_joined_event_sets_members_with_concatenated_guids()
    {
        Event(_codes.PartyJoinedEvent, new()
        {
            [_codes.Party.JoinedGuids] = G(1).Concat(G(2)).Concat(G(3)).ToArray(),
            [_codes.Party.JoinedNames] = new[] { "Nico", "Alice", "Bob" },
        });
        Fight();

        var snap = _meter.Snapshot(partyOnly: true);
        Assert.Equal(new[] { "Bob", "Alice", "Nico" }, snap.Players.Select(p => p.Name));
        Assert.Equal(600, snap.TotalDamage);
        Assert.Equal(0.5, snap.Players[0].DamageShare, 6);
        Assert.True(_meter.PartyDetected);
    }

    [Fact]
    public void Player_joined_left_and_disbanded()
    {
        Event(_codes.PartyJoinedEvent, new() { [_codes.Party.JoinedNames] = new object[] { "Nico", "Alice" }, [_codes.Party.JoinedGuids] = new[] { G(1), G(2) } });
        Event(_codes.PartyPlayerJoinedEvent, new() { [_codes.Party.PlayerGuid] = G(3), [_codes.Party.PlayerName] = "Bob" });
        Assert.Equal(new[] { "Nico", "Alice", "Bob" }, _meter.PartyMembers);

        Event(_codes.PartyPlayerLeftEvent, new() { [_codes.Party.PlayerGuid] = G(2) });
        Assert.Equal(new[] { "Nico", "Bob" }, _meter.PartyMembers);

        Event(_codes.PartyDisbandedEvent, new());
        Assert.False(_meter.PartyDetected);
        Assert.Equal(new[] { "Nico" }, _meter.PartyMembers);
    }

    [Fact]
    public void Party_joined_falls_back_to_first_name_array_when_indexes_moved()
    {
        Event(_codes.PartyJoinedEvent, new() { [3] = new[] { 18, 0 }, [5] = new[] { "Nico", "Alice" } });
        Assert.True(_meter.IsInParty("Alice"));
        Assert.False(_meter.IsInParty("Bob"));
    }

    [Fact]
    public void Member_update_rebuilds_a_party_formed_before_launch()
    {
        Event(_codes.PartyPlayerUpdatedEvent, new() { [0] = "Alice", [1] = true });
        Event(_codes.PartyPlayerUpdatedEvent, new() { [0] = "Bob" });
        Fight();
        Assert.Equal(3, _meter.Snapshot(partyOnly: true).Players.Count);
    }

    [Fact]
    public void Members_can_be_added_and_removed_by_hand_and_survive_zone_changes()
    {
        _meter.AddPartyMember("Random");
        _meter.ChangeZone();
        Assert.True(_meter.IsInParty("Random"));
        _meter.RemovePartyMember("Random");
        Assert.False(_meter.IsInParty("Random"));
    }

    [Fact]
    public void Fight_detail_can_be_limited_to_the_party()
    {
        _meter.AddPartyMember("Alice");
        Fight();
        var all = _meter.CurrentDetail();
        var party = all.OnlyPlayers(_meter.IsInParty);

        Assert.Equal(4, all.Players.Count);
        Assert.Equal(new[] { "Alice", "Nico" }, party.Players.Select(p => p.Name));
        Assert.Equal(300, party.TotalDamage);
        Assert.Equal(200.0 / 300, party.Players[0].DamageShare, 6);
        Assert.Same(all, all.OnlyPlayers(_ => true));
    }

    [Fact]
    public void Fame_adds_premium_and_satchel_bonuses()
    {
        Event(_codes.UpdateFameEvent, new() { [0] = 1L, [2] = 1000_0000L, [5] = true, [10] = 200_0000L });
        Assert.Equal(1700, _meter.Fame(T0).Session, 6); // 1000 × 1,5 + 200
    }
}
