namespace AlbionDpsMeter.Core.Meter;

/// <summary>
/// Agrège dégâts et soins infligés par les joueurs connus (vus via NewCharacter ou joueur local).
/// Les statistiques sont indexées par nom : les ids d'objets changent à chaque zone.
/// Thread-safe : la capture écrit, l'interface lit des instantanés.
/// </summary>
public sealed class DamageMeter
{
    private readonly object _lock = new();
    private readonly Dictionary<long, PlayerInfo> _players = new();
    private readonly Dictionary<string, Totals> _totals = new(StringComparer.Ordinal);
    private long? _localId;
    private string? _localName;
    private DateTime? _start;
    private DateTime? _last;

    /// <summary>Nouveau combat si aucun dégât/soin depuis ce délai (null = jamais automatique).</summary>
    public TimeSpan? AutoResetAfter { get; set; }

    public string? LocalPlayerName { get { lock (_lock) return _localName; } }

    public void SetLocalPlayer(long objectId, string name)
    {
        lock (_lock)
        {
            if (_localId is { } previous && previous != objectId) _players.Remove(previous);
            _localId = objectId;
            _localName = name;
            _players[objectId] = new PlayerInfo(name, _players.GetValueOrDefault(objectId)?.Guild);
        }
    }

    public void RegisterPlayer(long objectId, string name, string? guild = null)
    {
        lock (_lock) _players[objectId] = new PlayerInfo(name, string.IsNullOrEmpty(guild) ? null : guild);
    }

    /// <summary>
    /// Changement de vie de <paramref name="targetId"/> causé par <paramref name="causerId"/> :
    /// négatif = dégâts, positif = soin. Ignoré si l'auteur n'est pas un joueur connu.
    /// </summary>
    public void RecordHealthChange(long targetId, long causerId, double healthChange, DateTime timestamp)
    {
        if (healthChange == 0 || double.IsNaN(healthChange) || double.IsInfinity(healthChange)) return;

        lock (_lock)
        {
            if (!_players.TryGetValue(causerId, out var causer)) return;
            // Soin reçu par un non-joueur (mob qui régénère grâce à un joueur ?) : on ne compte que les soins sur joueurs.
            if (healthChange > 0 && !_players.ContainsKey(targetId)) return;
            // Dégâts d'un joueur sur lui-même (sacrifice de vie…) : pas des dégâts infligés.
            if (healthChange < 0 && targetId == causerId) return;

            if (AutoResetAfter is { } idle && _last is { } last && timestamp - last > idle) ResetLocked();

            _start ??= timestamp;
            if (_last is null || timestamp > _last) _last = timestamp;

            if (!_totals.TryGetValue(causer.Name, out var totals))
                _totals[causer.Name] = totals = new Totals();
            totals.Guild = causer.Guild ?? totals.Guild;
            if (healthChange < 0) totals.Damage += -healthChange;
            else totals.Heal += healthChange;
        }
    }

    public void Reset()
    {
        lock (_lock) ResetLocked();
    }

    private void ResetLocked()
    {
        _totals.Clear();
        _start = null;
        _last = null;
    }

    /// <summary>Durée du combat : du premier au dernier événement, au moins 1 s pour éviter des DPS absurdes.</summary>
    public MeterSnapshot Snapshot(MeterSort sort = MeterSort.Damage, bool onlyLocalPlayer = false)
    {
        lock (_lock)
        {
            if (_start is null || _last is null) return MeterSnapshot.Empty;

            var duration = _last.Value - _start.Value;
            var seconds = Math.Max(1.0, duration.TotalSeconds);

            var rows = _totals
                .Where(kv => !onlyLocalPlayer || kv.Key == _localName)
                .ToList();
            var totalDamage = rows.Sum(kv => kv.Value.Damage);
            var totalHeal = rows.Sum(kv => kv.Value.Heal);

            var players = rows
                .Select(kv => new PlayerStats(
                    kv.Key,
                    kv.Value.Guild,
                    kv.Key == _localName,
                    kv.Value.Damage,
                    kv.Value.Heal,
                    kv.Value.Damage / seconds,
                    kv.Value.Heal / seconds,
                    totalDamage > 0 ? kv.Value.Damage / totalDamage : 0,
                    totalHeal > 0 ? kv.Value.Heal / totalHeal : 0))
                .Where(s => sort == MeterSort.Damage ? s.Damage > 0 : s.Heal > 0)
                .OrderByDescending(s => sort == MeterSort.Damage ? s.Damage : s.Heal)
                .ThenBy(s => s.Name, StringComparer.Ordinal)
                .ToList();

            return new MeterSnapshot(duration, totalDamage, totalHeal, players);
        }
    }

    private sealed record PlayerInfo(string Name, string? Guild);

    private sealed class Totals
    {
        public double Damage;
        public double Heal;
        public string? Guild;
    }
}
