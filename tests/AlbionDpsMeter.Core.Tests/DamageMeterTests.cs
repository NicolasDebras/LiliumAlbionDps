using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.Core.Tests;

public class DamageMeterTests
{
    private static readonly DateTime T0 = new(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc);

    private static DamageMeter WithParty()
    {
        var meter = new DamageMeter();
        meter.SetLocalPlayer(1, "Nico");
        meter.RegisterPlayer(2, "Alice", "Lilium");
        meter.RegisterPlayer(3, "Bob");
        return meter;
    }

    [Fact]
    public void Empty_meter_gives_empty_snapshot()
    {
        Assert.True(new DamageMeter().Snapshot().IsEmpty);
        Assert.Same(MeterSnapshot.Empty, new DamageMeter().Snapshot());
    }

    [Fact]
    public void Damage_from_unknown_causer_is_ignored()
    {
        var meter = WithParty();
        meter.RecordHealthChange(targetId: 1, causerId: 999, healthChange: -500, T0); // un mob tape Nico
        Assert.True(meter.Snapshot().IsEmpty);
    }

    [Fact]
    public void Damage_is_summed_with_dps_and_share()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -300, T0);
        meter.RecordHealthChange(100, 2, -100, T0.AddSeconds(5));
        meter.RecordHealthChange(100, 1, -600, T0.AddSeconds(10));

        var snap = meter.Snapshot();
        Assert.Equal(TimeSpan.FromSeconds(10), snap.Duration);
        Assert.Equal(1000, snap.TotalDamage);
        Assert.Equal(new[] { "Nico", "Alice" }, snap.Players.Select(p => p.Name));

        var nico = snap.Players[0];
        Assert.True(nico.IsLocal);
        Assert.Equal(900, nico.Damage);
        Assert.Equal(90, nico.Dps);
        Assert.Equal(0.9, nico.DamageShare, 6);
        Assert.Equal("Lilium", snap.Players[1].Guild);
    }

    [Fact]
    public void Single_hit_uses_at_least_one_second()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -250, T0);
        Assert.Equal(250, meter.Snapshot().Players[0].Dps);
    }

    [Fact]
    public void Heals_on_players_are_counted_and_sorted()
    {
        var meter = WithParty();
        meter.RecordHealthChange(1, 3, 400, T0);
        meter.RecordHealthChange(3, 2, 100, T0.AddSeconds(4));
        meter.RecordHealthChange(100, 1, -50, T0.AddSeconds(4));

        var heals = meter.Snapshot(MeterSort.Heal);
        Assert.Equal(new[] { "Bob", "Alice" }, heals.Players.Select(p => p.Name));
        Assert.Equal(100, heals.Players[0].Hps);
        Assert.Equal(0.8, heals.Players[0].HealShare, 6);

        // Le classement dégâts ne montre que ceux qui ont infligé des dégâts.
        Assert.Equal("Nico", Assert.Single(meter.Snapshot(MeterSort.Damage).Players).Name);
    }

    [Fact]
    public void Heal_on_non_player_counts_but_self_damage_and_zero_are_ignored()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, 500, T0); // mannequin de soin : compté
        Assert.Equal(500, Assert.Single(meter.Snapshot(MeterSort.Heal).Players).Heal);
        meter.Reset();

        meter.RecordHealthChange(100, 999, 500, T0); // soigneur inconnu (mob) : ignoré
        meter.RecordHealthChange(1, 1, -200, T0);
        meter.RecordHealthChange(100, 1, 0, T0);
        meter.RecordHealthChange(100, 1, double.NaN, T0);
        Assert.True(meter.Snapshot().IsEmpty);
    }

    [Fact]
    public void Stats_follow_the_name_across_zones()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 2, -100, T0);
        meter.RegisterPlayer(77, "Alice"); // nouvelle zone, nouvel id
        meter.RecordHealthChange(100, 77, -100, T0.AddSeconds(2));
        Assert.Equal(200, Assert.Single(meter.Snapshot().Players).Damage);
    }

    [Fact]
    public void Local_player_change_forgets_old_id()
    {
        var meter = WithParty();
        meter.SetLocalPlayer(50, "Nico");
        meter.RecordHealthChange(100, 1, -100, T0); // ancien id : plus connu
        meter.RecordHealthChange(100, 50, -100, T0);
        Assert.Equal(100, Assert.Single(meter.Snapshot().Players).Damage);
        Assert.Equal("Nico", meter.LocalPlayerName);
    }

    [Fact]
    public void Only_local_player_filter()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.RecordHealthChange(100, 2, -300, T0);
        var snap = meter.Snapshot(onlyLocalPlayer: true);
        var nico = Assert.Single(snap.Players);
        Assert.Equal(1.0, nico.DamageShare);
        Assert.Equal(100, snap.TotalDamage);
    }

    [Fact]
    public void Reset_clears_stats_but_keeps_players()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.Reset();
        Assert.True(meter.Snapshot().IsEmpty);
        meter.RecordHealthChange(100, 2, -40, T0.AddMinutes(1));
        Assert.Equal("Alice", Assert.Single(meter.Snapshot().Players).Name);
    }

    [Fact]
    public void Auto_reset_starts_a_new_fight_after_idle()
    {
        var meter = WithParty();
        meter.AutoResetAfter = TimeSpan.FromSeconds(30);
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.RecordHealthChange(100, 1, -100, T0.AddSeconds(20));
        Assert.Equal(200, meter.Snapshot().TotalDamage);

        meter.RecordHealthChange(100, 2, -50, T0.AddSeconds(60));
        var snap = meter.Snapshot();
        Assert.Equal("Alice", Assert.Single(snap.Players).Name);
        Assert.Equal(TimeSpan.Zero, snap.Duration);
    }

    [Fact]
    public void Ties_are_sorted_by_name()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 3, -100, T0);
        meter.RecordHealthChange(100, 2, -100, T0);
        Assert.Equal(new[] { "Alice", "Bob" }, meter.Snapshot().Players.Select(p => p.Name));
    }
}
