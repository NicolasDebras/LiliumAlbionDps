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
}
