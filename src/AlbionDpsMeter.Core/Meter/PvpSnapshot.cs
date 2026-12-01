namespace AlbionDpsMeter.Core.Meter;

/// <summary>Un kill annoncé par le jeu, avec le groupe tel qu'il était à ce moment-là.</summary>
public sealed record KillRecord(
    DateTime Time,
    string Killer,
    string? KillerGuild,
    string Victim,
    string? VictimGuild,
    bool KillerInParty,
    bool VictimInParty);

/// <summary>Un membre du groupe sur la session PvP : seulement contre des joueurs (les mobs sont exclus).</summary>
public sealed record PvpPlayerStats(
    string Name,
    string? Guild,
    bool IsLocal,
    int Kills,
    int Deaths,
    double Damage,
    double Dps,
    double Heal,
    double Hps,
    double DamageTaken);

/// <summary>
/// Session PvP du groupe, depuis le lancement ou la dernière remise à zéro, tous combats confondus.
/// <see cref="ActiveTime"/> = secondes où le groupe a donné ou reçu des coups de joueurs : base du DPS.
/// </summary>
public sealed record PvpSnapshot(
    DateTime? Start,
    TimeSpan ActiveTime,
    double KillFame,
    int Kills,
    int Deaths,
    IReadOnlyList<PvpPlayerStats> Players,
    IReadOnlyList<KillRecord> Feed)
{
    public static PvpSnapshot Empty { get; } = new(null, TimeSpan.Zero, 0, 0, 0, Array.Empty<PvpPlayerStats>(), Array.Empty<KillRecord>());

    public bool IsEmpty => Players.Count == 0 && Feed.Count == 0 && KillFame <= 0;
}
