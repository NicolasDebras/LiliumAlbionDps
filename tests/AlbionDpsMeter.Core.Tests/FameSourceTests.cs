using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

/// <summary>Répartition de la fame : PvE, kill fame (PvP) et craft. Formes relevées en jeu (ZvZ et craft, novembre 2026).</summary>
public class FameSourceTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 21, 28, 42, DateTimeKind.Utc);

    private readonly AlbionCodes _codes = new();
    private readonly DamageMeter _meter = new();
    private readonly AlbionMessageRouter _router;
    private DateTime _now = T0;

    public FameSourceTests()
    {
        _router = new AlbionMessageRouter(_codes, _meter, () => _now);
        _meter.SetLocalPlayer(1, "Nico");
    }

    private void Event(int code, Dictionary<byte, object?> p)
    {
        p[_codes.EventCodeParameter] = (short)code;
        _router.OnEvent(new PhotonEvent(1, p));
    }

    // Fame totale du personnage : comme en jeu, elle augmente exactement du gain à chaque événement.
    private long _total = 11019748979059L;

    // Mob : fame de base (3), primes (4, 6, 9).
    private void PveFame() => Event(_codes.UpdateFameEvent, new()
    {
        [0] = 1L, [1] = _total += 303241543L, [2] = 303241543L, [3] = 47212000L, [4] = 201638160L, [5] = true, [6] = 0.17999995f, [9] = 100L,
    });

    // Kill fame en ZvZ et fame de craft : même forme, sans détail.
    private void PlainFame(long gained) => Event(_codes.UpdateFameEvent, new() { [0] = 1L, [1] = _total += gained, [2] = gained, [5] = true });

    // Vu en raid au début d'une session : 200 000 annoncés, sans le drapeau 5, avec 7, la fame totale ne bouge pas.
    private void NotEarnedFame(long gained, int marker) => Event(_codes.UpdateFameEvent, new() { [0] = 1L, [1] = _total, [2] = gained, [7] = marker });

    private void CraftedItem(string crafter) => Event(_codes.NewItemEvent, new()
    {
        [0] = 415288L, [1] = (short)7191, [2] = (short)8, [6] = crafter, [7] = (byte)1, [8] = 303750000L,
    });

    [Fact]
    public void Mob_fame_with_base_and_bonuses_is_pve()
    {
        PveFame();
        var fame = _meter.Fame(T0);
        Assert.Equal(30324.1543, fame.Pve, 4);
        Assert.Equal(0, fame.Pvp);
        Assert.Equal(fame.Session, fame.Pve + fame.Pvp + fame.Craft, 6);
    }

    [Fact]
    public void Fame_that_does_not_raise_the_total_is_ignored()
    {
        NotEarnedFame(2000000000L, 511);
        NotEarnedFame(2000000000L, 511);
        PveFame();
        NotEarnedFame(500000000L, 509);
        // Même avec le drapeau, une fame totale inchangée n'est pas un gain.
        Event(_codes.UpdateFameEvent, new() { [0] = 1L, [1] = _total, [2] = 500000000L, [5] = true });

        var fame = _meter.Fame(T0);
        Assert.Equal(30324.1543, fame.Session, 4);
        Assert.Equal(0, fame.Pvp);
        Assert.Equal(0, _meter.PvpSession().KillFame);
    }

    [Fact]
    public void Fame_without_details_is_kill_fame()
    {
        PlainFame(430747304L);
        _now = T0.AddSeconds(1);
        PlainFame(254928971L);
        PveFame();

        var fame = _meter.Fame(_now);
        Assert.Equal(68567.6275, fame.Pvp, 4);
        Assert.Equal(30324.1543, fame.Pve, 4);
        Assert.Equal(0, fame.Craft);
    }

    [Fact]
    public void Fame_followed_by_my_crafted_item_is_craft()
    {
        PlainFame(518400000L);
        CraftedItem("Nico");

        var fame = _meter.Fame(T0);
        Assert.Equal(51840, fame.Craft, 6);
        Assert.Equal(0, fame.Pvp);
        Assert.Equal(51840, fame.Session, 6);
    }

    [Fact]
    public void Fame_right_after_my_crafted_item_is_craft()
    {
        CraftedItem("Nico");
        _now = T0.AddMilliseconds(500);
        PlainFame(518400000L);
        Assert.Equal(51840, _meter.Fame(_now).Craft, 6);
    }

    [Fact]
    public void Someone_elses_item_or_a_late_item_leaves_kill_fame_alone()
    {
        PlainFame(430747304L);
        CraftedItem("Bob");
        _now = T0 + AlbionMessageRouter.CraftWindow + TimeSpan.FromSeconds(1);
        CraftedItem("Nico");

        var fame = _meter.Fame(_now);
        Assert.Equal(43074.7304, fame.Pvp, 4);
        Assert.Equal(0, fame.Craft);
    }

    [Fact]
    public void Reset_clears_every_source()
    {
        PveFame();
        PlainFame(430747304L);
        _meter.ResetSessionFame();
        var fame = _meter.Fame(T0);
        Assert.Equal(0, fame.Pve + fame.Pvp + fame.Craft);
    }
}
