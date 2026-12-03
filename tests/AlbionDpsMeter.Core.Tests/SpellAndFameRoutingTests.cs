using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

public class SpellAndFameRoutingTests
{
    private static readonly DateTime T0 = new(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc);

    private readonly AlbionCodes _codes = new();
    private readonly DamageMeter _meter = new();
    private readonly AlbionMessageRouter _router;

    public SpellAndFameRoutingTests() => _router = new AlbionMessageRouter(_codes, _meter, () => T0);

    private PhotonEvent Event(int code, Dictionary<byte, object?> p)
    {
        p[_codes.EventCodeParameter] = (short)code;
        return new PhotonEvent(1, p);
    }

    [Fact]
    public void Spell_index_is_read_from_single_and_batched_events()
    {
        _meter.RegisterPlayer(7, "Alice");
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [2] = -100f, [6] = 7, [7] = (short)321 }));
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [2] = -10f, [6] = 7 }));
        _router.OnEvent(Event(_codes.HealthUpdatesEvent, new()
        {
            [0] = 500L,
            [2] = new[] { -40f, -60f },
            [6] = new long[] { 7, 7 },
            [7] = new short[] { 321, 12 },
        }));
        _router.OnEvent(Event(_codes.HealthUpdatesEvent, new()
        {
            [0] = 500L,
            [2] = new[] { -5f },
            [6] = new long[] { 7 },
            [7] = (short)12, // même sort pour tout le lot
        }));

        var spells = _meter.CurrentDetail().Players.Single().Spells.ToDictionary(s => s.SpellIndex, s => s.Damage);
        Assert.Equal(140, spells[321]);
        Assert.Equal(65, spells[12]);
        Assert.Equal(10, spells[DamageMeter.UnknownSpell]);
    }

    [Fact]
    public void Invalid_spell_index_counts_as_unknown()
    {
        _meter.RegisterPlayer(7, "Alice");
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [2] = -100f, [6] = 7, [7] = (short)-1 }));
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [2] = -100f, [6] = 7, [7] = "x" }));
        var spell = Assert.Single(_meter.CurrentDetail().Players.Single().Spells);
        Assert.Equal(DamageMeter.UnknownSpell, spell.SpellIndex);
    }

    [Fact]
    public void Fame_event_is_scaled_and_other_players_are_ignored()
    {
        _meter.SetLocalPlayer(42, "Nico");
        // [5] : drapeau présent sur toute fame gagnée en jeu (voir AlbionCodes.Fame.EarnedFlag).
        _router.OnEvent(Event(_codes.UpdateFameEvent, new() { [0] = 42L, [1] = 10_000_000_000L, [2] = 12_340_000L, [5] = true }));
        _router.OnEvent(Event(_codes.UpdateFameEvent, new() { [0] = 43L, [2] = 50_000_000L, [5] = true }));
        Assert.Equal(1234, _meter.Fame(T0).Session, 6);
    }

    [Fact]
    public void Fame_falls_back_to_total_difference()
    {
        _router.OnEvent(Event(_codes.UpdateFameEvent, new() { [1] = 10_000_000L }));
        _router.OnEvent(Event(_codes.UpdateFameEvent, new() { [1] = 15_000_000L }));
        _router.OnEvent(Event(_codes.UpdateFameEvent, new() { [1] = 15_000_000L }));
        Assert.Equal(500, _meter.Fame(T0).Session, 6);
    }

    [Fact]
    public void Fame_codes_are_configurable()
    {
        var codes = AlbionCodes.FromJson("""{ "updateFameEvent": 90, "fame": { "fameGained": 4, "scale": 1 } }""");
        Assert.Equal(90, codes.UpdateFameEvent);
        Assert.Equal(4, codes.Fame.FameGained);
        Assert.Equal(1, codes.Fame.Scale);
        Assert.Equal(1, codes.Fame.TotalFame); // défaut conservé
        Assert.Equal(7, codes.HealthUpdate.SpellIndex);
    }
}
