using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.Core.Tests;

public class MeterFormatTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(849.6, "850")]
    [InlineData(1234, "1,2k")]
    [InlineData(12000, "12k")]
    [InlineData(2_500_000, "2,5M")]
    [InlineData(-1500, "-1,5k")]
    public void Compact(double value, string expected) => Assert.Equal(expected, MeterFormat.Compact(value));

    [Fact]
    public void Decimate_keeps_peaks_and_short_curves()
    {
        var shortCurve = new double[] { 1, 2, 3 };
        Assert.Same(shortCurve, MeterFormat.Decimate(shortCurve, 10));

        // 3 h 30 de raid : 12 600 secondes ramenées à 600 points, le pic d'Essence de corruption reste.
        var raid = new double[12_600];
        raid[4_321] = 141_024;
        raid[12_599] = 7;
        var reduced = MeterFormat.Decimate(raid, 600);
        Assert.Equal(600, reduced.Count);
        Assert.Equal(141_024, reduced.Max());
        Assert.Equal(4_321 * 600 / 12_600, reduced.ToList().IndexOf(141_024));
        Assert.Equal(7, reduced[^1]);
    }

    [Fact]
    public void Pauses_between_packs_are_removed_from_the_curve()
    {
        // Deux joueurs : un pack (0-2 s), 20 s de pause, un autre pack (23-24 s).
        var me = new double[25];
        var ally = new double[25];
        me[0] = 100; me[2] = 300; ally[1] = 50; me[24] = 200; ally[23] = 80;

        var combat = MeterFormat.CombatSeconds(new[] { me, ally });
        Assert.Equal(25, combat.Length);
        Assert.True(combat[7]);   // 5 s après le dernier coup : encore du combat
        Assert.False(combat[8]);  // pause
        Assert.False(combat[17]);
        Assert.True(combat[18]);  // 5 s avant le coup suivant

        var kept = MeterFormat.OnlyCombat(me, combat);
        Assert.Equal(8 + 7, kept.Length);
        Assert.Equal(me.Sum(), kept.Sum());

        var curve = MeterFormat.CombatCurve(me, combat);
        Assert.Equal(kept.Length, curve.Length);
        Assert.DoesNotContain(curve.Skip(1), v => v == 0); // plus de retour à zéro entre les packs
    }

    [Fact]
    public void Combat_seconds_of_nothing_is_empty()
    {
        Assert.Empty(MeterFormat.CombatSeconds(Array.Empty<double[]>()));
        Assert.All(MeterFormat.CombatSeconds(new[] { new double[30] }), Assert.False);
    }

    [Fact]
    public void Charts_refresh_less_often_in_long_fights()
    {
        Assert.Equal(TimeSpan.FromSeconds(0.5), MeterFormat.ChartRefreshInterval(TimeSpan.FromSeconds(40)));
        Assert.Equal(TimeSpan.FromSeconds(1), MeterFormat.ChartRefreshInterval(TimeSpan.FromMinutes(10)));
        Assert.Equal(TimeSpan.FromSeconds(5), MeterFormat.ChartRefreshInterval(TimeSpan.FromHours(3.5)));
    }

    [Fact]
    public void Fame_breakdown_skips_empty_sources()
    {
        Assert.Equal("PvE 95,6k · Kill 68,6k", MeterFormat.FameBreakdown(new FameStats(164175, 0, 0, 95608, 68568, 0)));
        Assert.Equal("Craft 51,8k", MeterFormat.FameBreakdown(new FameStats(51840, 0, 0, 0, 0, 51840)));
        Assert.Equal("", MeterFormat.FameBreakdown(new FameStats(0, 0, 0)));
    }

    [Fact]
    public void Duration_and_percent()
    {
        Assert.Equal("0:05", MeterFormat.Duration(TimeSpan.FromSeconds(5)));
        Assert.Equal("12:00", MeterFormat.Duration(TimeSpan.FromMinutes(12)));
        Assert.Equal("1:02:03", MeterFormat.Duration(new TimeSpan(1, 2, 3)));
        Assert.Equal("36 %", MeterFormat.Percent(0.356));
    }

    [Fact]
    public void Summary_lists_players_in_a_code_block()
    {
        var meter = new DamageMeter();
        meter.SetLocalPlayer(1, "Nico");
        meter.RegisterPlayer(2, "Alice");
        var t0 = new DateTime(2026, 1, 1);
        meter.RecordHealthChange(100, 1, -3000, t0);
        meter.RecordHealthChange(100, 2, -1000, t0.AddSeconds(10));
        meter.RecordHealthChange(1, 2, 500, t0.AddSeconds(10));

        var damage = MeterFormat.Summary(meter.Snapshot(), MeterSort.Damage);
        Assert.Equal(
            "⚔️ Dégâts — 0:10 — total 4k\n```\n" +
            " 1. Nico" + new string(' ', 17) + "3k     300/s   75 %\n" +
            " 2. Alice" + new string(' ', 16) + "1k     100/s   25 %\n```",
            damage);

        var heal = MeterFormat.Summary(meter.Snapshot(MeterSort.Heal), MeterSort.Heal, top: 1);
        Assert.StartsWith("💚 Soins — 0:10 — total 500", heal);
        Assert.Contains("Alice", heal);
    }

    [Fact]
    public void Smooth_is_a_trailing_average()
    {
        Assert.Equal(new double[] { 10, 5, 10, 10 }, MeterFormat.Smooth(new double[] { 10, 0, 20, 10 }, window: 3));
        Assert.Empty(MeterFormat.Smooth(Array.Empty<double>()));
        Assert.Equal(new double[] { 4, 2 }, MeterFormat.Smooth(new double[] { 4, 2 }, window: 0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(1, 1)]
    [InlineData(1.2, 2)]
    [InlineData(2300, 2500)]
    [InlineData(4100, 5000)]
    [InlineData(5000, 5000)]
    [InlineData(7200, 10000)]
    public void Nice_ceiling_rounds_up_to_readable_steps(double value, double expected)
    {
        Assert.Equal(expected, MeterFormat.NiceCeiling(value), 6);
    }

    [Theory]
    [InlineData(2500, 5)]
    [InlineData(2000, 4)]
    [InlineData(5000, 5)]
    [InlineData(1000, 4)]
    [InlineData(250, 5)]
    [InlineData(0, 4)]
    public void Axis_divisions_give_round_ticks(double top, int expected)
    {
        Assert.Equal(expected, MeterFormat.AxisDivisions(top));
    }

    [Fact]
    public void Fight_label_shows_time_duration_damage_and_fame()
    {
        var start = new DateTime(2026, 11, 28, 20, 14, 0, DateTimeKind.Local);
        var fight = new FightDetail(Guid.NewGuid(), start, TimeSpan.FromSeconds(92), 1_200_000, 0, 0, Array.Empty<PlayerDetail>());
        Assert.Equal("20:14 · 1:32 · 1,2M", MeterFormat.FightLabel(fight));
        Assert.Equal("20:14 · 1:32 · 1,2M · 3,5k fame", MeterFormat.FightLabel(fight with { Fame = 3500 }));
        Assert.Equal("— · 0:00 · 0", MeterFormat.FightLabel(FightDetail.Empty));
    }
}
