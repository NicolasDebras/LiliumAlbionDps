namespace AlbionDpsMeter.Core.Meter;

/// <summary>
/// Cumul de la session PvP du groupe (voir <see cref="PvpSnapshot"/>). Pas de verrou propre : toujours utilisée
/// par <see cref="DamageMeter"/> sous le sien.
/// </summary>
internal sealed class PvpSession
{
    /// <summary>Kills gardés dans le fil (les plus récents).</summary>
    public const int MaxFeed = 200;

    private readonly Dictionary<string, Totals> _players = new(StringComparer.Ordinal);
    private readonly HashSet<long> _activeSeconds = new();
    private readonly List<KillRecord> _feed = new();
    private DateTime? _start;
    private double _killFame;
    private int _kills;
    private int _deaths;

    /// <summary>
    /// Un soin entre joueurs n'est du PvP que s'il tombe pendant un affrontement : sinon le soigneur du groupe en
    /// donjon (mobs) remplirait la session PvP.
    /// </summary>
    public static readonly TimeSpan HealWindow = TimeSpan.FromSeconds(15);

    private DateTime? _lastDamage;

    /// <summary>Coup entre deux joueurs différents, au moins l'un des deux du groupe.</summary>
    public void RecordHit(string causer, string? causerGuild, bool causerInParty, string target, string? targetGuild,
        bool targetInParty, double healthChange, DateTime timestamp)
    {
        if (healthChange > 0)
        {
            if (_lastDamage is not { } last || (timestamp - last).Duration() > HealWindow) return;
        }
        else if (_lastDamage is null || timestamp > _lastDamage) _lastDamage = timestamp;

        _start ??= timestamp;
        _activeSeconds.Add(timestamp.Ticks / TimeSpan.TicksPerSecond);
        var amount = Math.Abs(healthChange);
        if (causerInParty)
        {
            var t = For(causer, causerGuild);
            if (healthChange > 0) t.Heal += amount;
            else t.Damage += amount;
        }
        if (targetInParty && healthChange < 0) For(target, targetGuild).DamageTaken += amount;
    }

    public void RecordKill(KillRecord kill)
    {
        if (!kill.KillerInParty && !kill.VictimInParty) return;
        _start ??= kill.Time;
        if (kill.KillerInParty)
        {
            _kills++;
            For(kill.Killer, kill.KillerGuild).Kills++;
        }
        if (kill.VictimInParty)
        {
            _deaths++;
            For(kill.Victim, kill.VictimGuild).Deaths++;
        }
        _feed.Add(kill);
        if (_feed.Count > MaxFeed) _feed.RemoveAt(0);
    }

    /// <summary>Négatif : fame reconnue après coup comme celle d'un craft (le total ne descend pas sous zéro).</summary>
    public void AddKillFame(double amount, DateTime timestamp)
    {
        if (amount > 0) _start ??= timestamp;
        _killFame = Math.Max(0, _killFame + amount);
    }

    public PvpSnapshot Snapshot(string? localName)
    {
        var seconds = Math.Max(1, _activeSeconds.Count);
        var players = _players
            .Select(kv => new PvpPlayerStats(
                kv.Key, kv.Value.Guild, kv.Key == localName, kv.Value.Kills, kv.Value.Deaths,
                kv.Value.Damage, kv.Value.Damage / seconds, kv.Value.Heal, kv.Value.Heal / seconds, kv.Value.DamageTaken))
            .OrderByDescending(p => p.Damage)
            .ThenByDescending(p => p.Heal)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .ToArray();
        var feed = _feed.AsEnumerable().Reverse().ToArray();
        return new PvpSnapshot(_start, TimeSpan.FromSeconds(_activeSeconds.Count), _killFame, _kills, _deaths, players, feed);
    }

    private Totals For(string name, string? guild)
    {
        if (!_players.TryGetValue(name, out var totals)) _players[name] = totals = new Totals();
        if (!string.IsNullOrEmpty(guild)) totals.Guild = guild;
        return totals;
    }

    private sealed class Totals
    {
        public string? Guild;
        public int Kills;
        public int Deaths;
        public double Damage;
        public double Heal;
        public double DamageTaken;
    }
}
