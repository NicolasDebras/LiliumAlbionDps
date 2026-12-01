namespace AlbionDpsMeter.Core.Meter;

/// <summary>Dégâts et soins d'un joueur avec un sort. <see cref="SpellIndex"/> = -1 : sort non transmis par le jeu.</summary>
public sealed record SpellStats(
    int SpellIndex,
    double Damage,
    double Heal,
    int Hits,
    int HealHits,
    double MaxHit,
    double MaxHeal);

/// <summary>Tout ce qu'on sait d'un joueur sur un combat (vue détaillée).</summary>
public sealed record PlayerDetail(
    string Name,
    string? Guild,
    bool IsLocal,
    double Damage,
    double Heal,
    double Dps,
    double Hps,
    double DamageShare,
    double HealShare,
    int Hits,
    double MaxHit,
    int HealHits,
    double MaxHeal,
    double DamageTaken,
    double HealReceived,
    IReadOnlyList<SpellStats> Spells,
    IReadOnlyList<double> DamagePerSecond,
    IReadOnlyList<double> HealPerSecond)
{
    public double AverageHit => Hits > 0 ? Damage / Hits : 0;
    public double AverageHeal => HealHits > 0 ? Heal / HealHits : 0;
}

/// <summary>Un combat complet, figé (historique) ou instantané du combat en cours.</summary>
public sealed record FightDetail(
    Guid Id,
    DateTime? Start,
    TimeSpan Duration,
    double TotalDamage,
    double TotalHeal,
    double Fame,
    IReadOnlyList<PlayerDetail> Players)
{
    public static FightDetail Empty { get; } = new(Guid.Empty, null, TimeSpan.Zero, 0, 0, 0, Array.Empty<PlayerDetail>());

    public bool IsEmpty => Players.Count == 0 && Fame <= 0;

    /// <summary>
    /// Même combat limité à certains joueurs (ex. le groupe) : totaux, DPS et parts recalculés sur eux seuls.
    /// La fame et la durée ne changent pas.
    /// </summary>
    public FightDetail OnlyPlayers(Func<string, bool> keep)
    {
        var kept = Players.Where(p => keep(p.Name)).ToList();
        if (kept.Count == Players.Count) return this;
        var damage = kept.Sum(p => p.Damage);
        var heal = kept.Sum(p => p.Heal);
        return this with
        {
            TotalDamage = damage,
            TotalHeal = heal,
            Players = kept
                .Select(p => p with
                {
                    DamageShare = damage > 0 ? p.Damage / damage : 0,
                    HealShare = heal > 0 ? p.Heal / heal : 0,
                })
                .ToArray(),
        };
    }

    /// <summary>Meilleur joueur aux dégâts (null si personne n'a tapé).</summary>
    public PlayerDetail? TopDamage => Players.Where(p => p.Damage > 0).MaxBy(p => p.Damage);
}

/// <summary>
/// Fame du joueur local sur la session (depuis le lancement ou la dernière remise à zéro) ; <see cref="Pve"/>,
/// <see cref="Pvp"/> (kill fame) et <see cref="Craft"/> en sont la répartition.
/// </summary>
public sealed record FameStats(double Session, double PerHour, double CurrentFight, double Pve = 0, double Pvp = 0, double Craft = 0);

/// <summary>Origine d'un gain de fame.</summary>
public enum FameSource { Pve, Pvp, Craft }
