using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

/// <summary>Session PvP du groupe : seulement entre joueurs, seulement le groupe, sur toute la soirée.</summary>
public class PvpSessionTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 21, 28, 0, DateTimeKind.Utc);

    private readonly AlbionCodes _codes = new();
    private readonly DamageMeter _meter = new();
    private readonly AlbionMessageRouter _router;
    private DateTime _now = T0;

    // Ids : 1 moi, 2 Alice (groupe), 3 Bob (allié hors groupe), 10/11 ennemis, 100 mob.
    public PvpSessionTests()
    {
        _router = new AlbionMessageRouter(_codes, _meter, () => _now);
        _meter.SetLocalPlayer(1, "Nico", guild: "XXX");
        _meter.RegisterPlayer(2, "Alice", "XXX");
        _meter.RegisterPlayer(3, "Bob", "Scourge");
        _meter.RegisterPlayer(10, "BORDOM", "Woof Woof");
        _meter.RegisterPlayer(11, "frag", "Woof Woof");
        _meter.AddPartyMember("Alice");
    }

    private void Event(int code, Dictionary<byte, object?> p)
    {
        p[_codes.EventCodeParameter] = (short)code;
        _router.OnEvent(new PhotonEvent(1, p));
    }

    // Forme relevée dans la ZvZ du 30/11 (événement 164).
    private void Kill(string victim, string victimGuild, string killer, string killerGuild) => Event(_codes.KillEvent, new()
    {
        [0] = new[] { 247.09f, 208.31f }, [1] = 54578L, [2] = victim, [3] = victimGuild,
        [4] = Enumerable.Repeat((byte)0xF5, 16).ToArray(), [5] = (byte)0, [6] = true, [7] = 352.9f, [8] = true,
        [9] = 57921L, [10] = killer, [11] = killerGuild, [12] = Enumerable.Repeat((byte)0xA0, 16).ToArray(),
        [13] = (byte)0, [14] = true, [15] = 10882.27f, [16] = true, [17] = true,
    });

    private PvpPlayerStats Row(string name) => Assert.Single(_meter.PvpSession().Players, p => p.Name == name);

    [Fact]
    public void Only_hits_between_players_involving_the_party_count()
    {
        _meter.RecordHealthChange(10, 1, -500, T0);     // moi → ennemi
        _meter.RecordHealthChange(1, 10, -300, T0);     // ennemi → moi
        _meter.RecordHealthChange(100, 1, -9000, T0);   // moi → mob : PvE
        _meter.RecordHealthChange(11, 3, -700, T0);     // allié hors groupe → ennemi
        _meter.RecordHealthChange(10, 11, 200, T0);     // soin entre ennemis

        var pvp = _meter.PvpSession();
        Assert.Equal(new[] { "Nico" }, pvp.Players.Select(p => p.Name));
        Assert.Equal(500, Row("Nico").Damage);
        Assert.Equal(300, Row("Nico").DamageTaken);
        Assert.Equal("XXX", Row("Nico").Guild);
    }

    [Fact]
    public void Party_heals_count_only_during_a_player_fight()
    {
        _meter.RecordHealthChange(1, 2, 400, T0);                  // soin en donjon : pas de PvP
        Assert.True(_meter.PvpSession().IsEmpty);

        _meter.RecordHealthChange(2, 10, -600, T0.AddSeconds(30)); // un ennemi frappe Alice
        _meter.RecordHealthChange(1, 2, 250, T0.AddSeconds(35));   // Alice me soigne pendant le combat
        _meter.RecordHealthChange(1, 2, 999, T0.AddSeconds(90));   // bien après : plus du PvP

        Assert.Equal(250, Row("Alice").Heal);
        Assert.Equal(600, Row("Alice").DamageTaken);
    }

    [Fact]
    public void Dps_uses_seconds_of_player_fighting()
    {
        _meter.RecordHealthChange(10, 1, -1000, T0);
        _meter.RecordHealthChange(10, 1, -1000, T0.AddSeconds(1));
        _meter.RecordHealthChange(10, 1, -1000, T0.AddMinutes(30)); // 30 min plus tard : 3 s actives en tout

        var pvp = _meter.PvpSession();
        Assert.Equal(TimeSpan.FromSeconds(3), pvp.ActiveTime);
        Assert.Equal(1000, Row("Nico").Dps, 6);
    }

    [Fact]
    public void Hits_of_a_player_identified_later_are_counted_once()
    {
        _meter.RecordHealthChange(1, 12, -450, T0); // auteur inconnu : en attente
        Assert.True(_meter.PvpSession().IsEmpty);

        _meter.RegisterPlayer(12, "Hypex771", "Woof Woof");
        Assert.Equal(450, Row("Nico").DamageTaken);
        _meter.RegisterPlayer(12, "Hypex771", "Woof Woof");
        Assert.Equal(450, Row("Nico").DamageTaken);
    }

    [Fact]
    public void Kills_and_deaths_of_the_party_feed_the_session()
    {
        Kill("Neswra", "Woof Woof", "Alice", "XXX");
        _now = T0.AddSeconds(10);
        Kill("Nico", "XXX", "BORDOM", "Woof Woof");
        Kill("Cookieman", "Woof Woof", "Bob", "Scourge"); // sans le groupe : ignoré

        var pvp = _meter.PvpSession();
        Assert.Equal(1, pvp.Kills);
        Assert.Equal(1, pvp.Deaths);
        Assert.Equal(1, Row("Alice").Kills);
        Assert.Equal(1, Row("Nico").Deaths);
        Assert.Equal(new[] { "Nico", "Neswra" }, pvp.Feed.Select(k => k.Victim)); // plus récent d'abord
        Assert.True(pvp.Feed[0].VictimInParty);
        Assert.Equal("BORDOM", pvp.Feed[0].Killer);
    }

    [Fact]
    public void Kill_fame_follows_the_session_and_leaves_with_a_craft()
    {
        Event(_codes.UpdateFameEvent, new() { [0] = 1L, [1] = 11020179726363L, [2] = 430747304L, [5] = true });
        Assert.Equal(43074.7304, _meter.PvpSession().KillFame, 4);

        Event(_codes.NewItemEvent, new() { [0] = 415288L, [6] = "Nico" }); // c'était un craft
        Assert.Equal(0, _meter.PvpSession().KillFame);
    }

    [Fact]
    public void Session_survives_new_fights_and_zone_changes_until_its_own_reset()
    {
        _meter.RecordHealthChange(10, 1, -500, T0);
        Kill("BORDOM", "Woof Woof", "Nico", "XXX");
        _meter.Reset();
        _meter.ChangeZone(T0.AddMinutes(1));
        Assert.Equal(500, Row("Nico").Damage);
        Assert.Equal(1, _meter.PvpSession().Kills);

        _meter.ResetPvpSession();
        Assert.True(_meter.PvpSession().IsEmpty);
        Assert.Null(_meter.PvpSession().Start);
    }

    [Fact]
    public void Join_gives_the_local_player_guild()
    {
        _router.OnResponse(new PhotonResponse(1, 0, null, new Dictionary<byte, object?>
        {
            [_codes.OperationCodeParameter] = (short)_codes.JoinOperation,
            [_codes.Join.ObjectId] = 863344L,
            [_codes.Join.Guid] = Enumerable.Repeat((byte)9, 16).ToArray(),
            [_codes.Join.Name] = "Nico",
            [_codes.Join.Guild] = "XXX",
            [79] = "DIOR",
        }));
        _meter.RecordHealthChange(100, 863344, -50, T0);
        Assert.Equal("XXX", Assert.Single(_meter.CurrentDetail().Players).Guild);
    }

    [Fact]
    public void Summary_lists_kills_deaths_and_damage()
    {
        _meter.RecordHealthChange(10, 1, -1500, T0);
        Kill("BORDOM", "Woof Woof", "Nico", "XXX");
        var text = MeterFormat.PvpSummary(_meter.PvpSession());
        Assert.StartsWith("🗡️ Session PvP — 1 kills / 0 morts", text);
        Assert.Contains("Nico", text);
        Assert.Contains("1/0", text);
        Assert.Contains("1,5k", text);
    }
}
