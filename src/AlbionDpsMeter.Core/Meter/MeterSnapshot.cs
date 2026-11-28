namespace AlbionDpsMeter.Core.Meter;

public sealed record PlayerStats(
    string Name,
    string? Guild,
    bool IsLocal,
    double Damage,
    double Heal,
    double Dps,
    double Hps,
    double DamageShare,
    double HealShare);

public sealed record MeterSnapshot(
    TimeSpan Duration,
    double TotalDamage,
    double TotalHeal,
    IReadOnlyList<PlayerStats> Players)
{
    public static MeterSnapshot Empty { get; } = new(TimeSpan.Zero, 0, 0, Array.Empty<PlayerStats>());

    public bool IsEmpty => Players.Count == 0;
}

public enum MeterSort { Damage, Heal }
