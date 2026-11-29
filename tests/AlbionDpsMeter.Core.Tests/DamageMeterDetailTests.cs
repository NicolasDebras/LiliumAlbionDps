using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.Core.Tests;

/// <summary>Vue détaillée : coups, reçus, sorts, courbe, historique et fame.</summary>
public class DamageMeterDetailTests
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
    public void Detail_counts_hits_max_and_average()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -300, T0);
        meter.RecordHealthChange(100, 1, -100, T0.AddSeconds(1));
        meter.RecordHealthChange(2, 1, 50, T0.AddSeconds(1));

        var nico = meter.CurrentDetail().Players.Single(p => p.Name == "Nico");
        Assert.True(nico.IsLocal);
        Assert.Equal(2, nico.Hits);
        Assert.Equal(300, nico.MaxHit);
        Assert.Equal(200, nico.AverageHit);
        Assert.Equal(1, nico.HealHits);
        Assert.Equal(50, nico.MaxHeal);
        Assert.Equal(50, nico.AverageHeal);
    }

    [Fact]
    public void Damage_taken_and_heal_received_are_tracked_even_from_mobs()
    {
        var meter = WithParty();
        meter.RecordHealthChange(1, 999, -500, T0);             // un mob tape Nico
        meter.RecordHealthChange(1, 2, -100, T0);               // Alice tape Nico
        meter.RecordHealthChange(1, 3, 250, T0.AddSeconds(2));  // Bob soigne Nico

        var detail = meter.CurrentDetail();
        var nico = detail.Players.Single(p => p.Name == "Nico");
        Assert.Equal(600, nico.DamageTaken);
        Assert.Equal(250, nico.HealReceived);
        Assert.Equal(0, nico.Damage);
        Assert.Equal(100, detail.Players.Single(p => p.Name == "Alice").Damage);
        Assert.Equal("Alice", detail.Players[0].Name);
        // Le classement simple ne montre toujours que ceux qui ont infligé des dégâts.
        Assert.Equal("Alice", Assert.Single(meter.Snapshot().Players).Name);
    }

    [Fact]
    public void Self_damage_is_neither_dealt_nor_taken()
    {
        var meter = WithParty();
        meter.RecordHealthChange(1, 1, -200, T0);
        Assert.True(meter.CurrentDetail().IsEmpty);
    }

    [Fact]
    public void Spells_are_split_with_unknown_bucket()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -300, T0, spellIndex: 12);
        meter.RecordHealthChange(100, 1, -200, T0, spellIndex: 12);
        meter.RecordHealthChange(100, 1, -600, T0, spellIndex: 40);
        meter.RecordHealthChange(100, 1, -50, T0);
        meter.RecordHealthChange(1, 1, 80, T0, spellIndex: 40);

        var spells = meter.CurrentDetail().Players.Single().Spells;
        Assert.Equal(new[] { 40, 12, DamageMeter.UnknownSpell }, spells.Select(s => s.SpellIndex));
        var s12 = spells.Single(s => s.SpellIndex == 12);
        Assert.Equal(500, s12.Damage);
        Assert.Equal(2, s12.Hits);
        Assert.Equal(300, s12.MaxHit);
        var s40 = spells.Single(s => s.SpellIndex == 40);
        Assert.Equal(600, s40.Damage);
        Assert.Equal(80, s40.Heal);
        Assert.Equal(1, s40.HealHits);
        Assert.Equal(80, s40.MaxHeal);
    }

    [Fact]
    public void Timeline_has_one_value_per_second()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.RecordHealthChange(100, 1, -50, T0.AddMilliseconds(400));
        meter.RecordHealthChange(100, 2, -10, T0.AddSeconds(3.5));
        meter.RecordHealthChange(1, 1, 20, T0.AddSeconds(2));

        var detail = meter.CurrentDetail();
        var nico = detail.Players.Single(p => p.Name == "Nico");
        Assert.Equal(new double[] { 150, 0, 0, 0 }, nico.DamagePerSecond);
        Assert.Equal(new double[] { 0, 0, 20, 0 }, nico.HealPerSecond);
        Assert.Equal(new double[] { 0, 0, 0, 10 }, detail.Players.Single(p => p.Name == "Alice").DamagePerSecond);
    }

    [Fact]
    public void Reset_archives_the_fight_newest_first()
    {
        var meter = WithParty();
        meter.Reset(); // combat vide : rien d'archivé
        Assert.Empty(meter.History);

        meter.RecordHealthChange(100, 1, -100, T0);
        meter.Reset();
        meter.RecordHealthChange(100, 2, -300, T0.AddMinutes(1));
        meter.Reset();

        var history = meter.History;
        Assert.Equal(new double[] { 300, 100 }, history.Select(f => f.TotalDamage));
        Assert.Equal("Alice", history[0].TopDamage?.Name);
        Assert.Equal(T0, history[1].Start);
        Assert.NotEqual(history[0].Id, history[1].Id);
        Assert.True(meter.CurrentDetail().IsEmpty);
    }

    [Fact]
    public void History_is_capped()
    {
        var meter = WithParty();
        for (var i = 1; i <= DamageMeter.HistorySize + 3; i++)
        {
            meter.RecordHealthChange(100, 1, -i, T0.AddMinutes(i));
            meter.Reset();
        }
        var history = meter.History;
        Assert.Equal(DamageMeter.HistorySize, history.Count);
        Assert.Equal(DamageMeter.HistorySize + 3, history[0].TotalDamage);
    }

    [Fact]
    public void Auto_reset_archives_the_previous_fight()
    {
        var meter = WithParty();
        meter.AutoResetAfter = TimeSpan.FromSeconds(30);
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.RecordHealthChange(100, 1, -100, T0.AddSeconds(60));
        Assert.Equal(100, Assert.Single(meter.History).TotalDamage);
    }

    [Fact]
    public void Fame_is_counted_per_fight_and_per_session()
    {
        var meter = WithParty();
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.RecordFame(1200, T0.AddSeconds(5));
        meter.RecordFame(-5, T0);
        meter.RecordFame(double.NaN, T0);
        Assert.Equal(1200, meter.Fame(T0.AddSeconds(5)).CurrentFight);

        meter.Reset();
        Assert.Equal(1200, meter.History[0].Fame);
        meter.RecordFame(800, T0.AddMinutes(30));

        var fame = meter.Fame(T0.AddSeconds(5).AddHours(1));
        Assert.Equal(2000, fame.Session);
        Assert.Equal(800, fame.CurrentFight);
        Assert.Equal(2000, fame.PerHour, 6);
    }

    [Fact]
    public void Fame_per_hour_uses_at_least_one_minute_and_session_reset()
    {
        var meter = WithParty();
        meter.RecordFame(100, T0);
        Assert.Equal(6000, meter.Fame(T0.AddSeconds(1)).PerHour, 6);

        meter.ResetSessionFame();
        var fame = meter.Fame(T0.AddMinutes(5));
        Assert.Equal(0, fame.Session);
        Assert.Equal(0, fame.PerHour);
        Assert.Equal(100, fame.CurrentFight); // le combat garde sa fame
    }

    [Fact]
    public void Fame_only_fight_is_archived()
    {
        var meter = WithParty();
        meter.RecordFame(50, T0);
        meter.Reset();
        var fight = Assert.Single(meter.History);
        Assert.Equal(50, fight.Fame);
        Assert.Null(fight.Start);
    }
}
