namespace AlbionDpsMeter.Core.Meter;

/// <summary>
/// Agrège dégâts et soins infligés par les joueurs connus (vus via NewCharacter ou joueur local),
/// les dégâts / soins reçus, la répartition par sort, la courbe par seconde et la fame du joueur local.
/// Les statistiques sont indexées par nom : les ids d'objets changent à chaque zone.
/// Chaque remise à zéro archive le combat dans <see cref="History"/>.
/// Thread-safe : la capture écrit, l'interface lit des instantanés.
/// </summary>
public sealed class DamageMeter
{
    public const int HistorySize = 10;
    /// <summary>Clé des coups dont le jeu n'a pas transmis le sort.</summary>
    public const int UnknownSpell = -1;
    /// <summary>Durée minimale prise en compte pour la fame/heure, pour éviter des valeurs absurdes au début.</summary>
    private static readonly TimeSpan MinFameWindow = TimeSpan.FromMinutes(1);

    /// <summary>Limites de la mise en attente (les mobs aussi sont des auteurs inconnus).</summary>
    public const int MaxPendingEntities = 500;
    public const int MaxPendingHitsPerEntity = 2000;

    private readonly object _lock = new();
    private readonly Dictionary<long, PlayerInfo> _players = new();
    private readonly Dictionary<long, List<PendingHit>> _pending = new();
    /// <summary>Groupe : nom → guid (null si ajouté à la main ou par mise à jour de membre).</summary>
    private readonly Dictionary<string, string?> _party = new(StringComparer.Ordinal);
    /// <summary>Membres déduits par <see cref="AddSeenPartyMember"/> (retirés si l'heuristique s'emballe).</summary>
    private readonly HashSet<string> _seenMembers = new(StringComparer.Ordinal);
    /// <summary>Liste exacte donnée par le jeu (on rejoint ou crée le groupe) : l'heuristique ne sert plus.</summary>
    private bool _partyFromGame;
    private bool _seenHeuristicOff;

    /// <summary>Taille maximale d'un groupe dans Albion, joueur local compris.</summary>
    public const int MaxPartySize = 20;
    private bool _sawHealthEvents;
    private readonly List<FightDetail> _history = new();
    private Fight _fight = new();
    private long? _localId;
    private string? _localName;
    private string? _localGuid;
    private double _sessionFame;
    private PvpSession _pvp = new();
    private readonly double[] _sessionFameBySource = new double[Enum.GetValues<FameSource>().Length];
    private DateTime? _sessionFameStart;

    /// <summary>Nouveau combat si aucun dégât/soin depuis ce délai (null = jamais automatique).</summary>
    public TimeSpan? AutoResetAfter { get; set; }

    public string? LocalPlayerName { get { lock (_lock) return _localName; } }
    public long? LocalPlayerId { get { lock (_lock) return _localId; } }

    /// <summary>Combats terminés, le plus récent en tête (au plus <see cref="HistorySize"/>).</summary>
    public IReadOnlyList<FightDetail> History { get { lock (_lock) return _history.ToArray(); } }

    /// <summary>
    /// Vrai si des combats ont été vus sans que le joueur local soit identifié (meter lancé alors qu'on était
    /// déjà dans la zone) : un changement de zone suffit, pas besoin de déco/reco ni de rejoindre le groupe.
    /// </summary>
    public bool NeedsZoneChange { get { lock (_lock) return _localId is null && _sawHealthEvents; } }

    /// <summary>Coups d'auteurs pas encore identifiés, gardés pour leur être attribués plus tard (même zone).</summary>
    public int PendingHitCount { get { lock (_lock) return _pending.Values.Sum(l => l.Count); } }

    /// <summary>Vrai dès que le jeu a décrit le groupe (ou qu'un membre a été ajouté à la main).</summary>
    public bool PartyDetected { get { lock (_lock) return _party.Count > 0; } }

    /// <summary>Membres connus du groupe, joueur local compris.</summary>
    public IReadOnlyList<string> PartyMembers
    {
        get
        {
            lock (_lock)
            {
                var names = _party.Keys.ToList();
                if (_localName is { } me && !names.Contains(me, StringComparer.Ordinal)) names.Insert(0, me);
                return names;
            }
        }
    }

    /// <summary>Le joueur local fait toujours partie de « son » groupe, même seul.</summary>
    public bool IsInParty(string name)
    {
        lock (_lock) return IsInPartyLocked(name);
    }

    private bool IsInPartyLocked(string name) => name == _localName || _party.ContainsKey(name);

    /// <summary>On rejoint un groupe : la liste complète remplace l'ancienne.</summary>
    public void SetParty(IEnumerable<(string Name, string? Guid)> members)
    {
        lock (_lock)
        {
            ClearPartyLocked();
            foreach (var (name, guid) in members) AddPartyMemberLocked(name, guid);
            _partyFromGame = true;
        }
    }

    /// <summary>
    /// Joueur aperçu dans un événement qui concerne d'habitude le groupe (partage de fame, crédits de kill), pour
    /// retrouver un groupe formé avant le lancement. Ignoré si le jeu a déjà donné la liste exacte. En ZvZ, ces
    /// événements citent tous les participants (alliés et ennemis) : au-delà de <see cref="MaxPartySize"/>
    /// ce n'est plus un groupe, les joueurs ajoutés ainsi sont retirés et l'heuristique coupée jusqu'au prochain groupe.
    /// </summary>
    public void AddSeenPartyMember(string name)
    {
        lock (_lock)
        {
            if (_partyFromGame || _seenHeuristicOff || string.IsNullOrWhiteSpace(name) || _party.ContainsKey(name)) return;
            var others = _party.Keys.Count(n => n != _localName);
            if (name != _localName && others + 1 >= MaxPartySize)
            {
                foreach (var seen in _seenMembers) _party.Remove(seen);
                _seenMembers.Clear();
                _seenHeuristicOff = true;
                return;
            }
            _party[name] = null;
            _seenMembers.Add(name);
        }
    }

    public void AddPartyMember(string name, string? guid = null)
    {
        lock (_lock) AddPartyMemberLocked(name, guid);
    }

    private void AddPartyMemberLocked(string name, string? guid)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        _party[name] = guid ?? _party.GetValueOrDefault(name);
    }

    public void RemovePartyMember(string name)
    {
        lock (_lock)
        {
            _party.Remove(name);
            _seenMembers.Remove(name);
        }
    }

    /// <summary>
    /// Un membre quitte le groupe : le jeu ne donne que son guid. Si c'est le joueur local, c'est lui qui part :
    /// il n'a plus de groupe.
    /// </summary>
    public void RemovePartyMemberByGuid(string guid)
    {
        lock (_lock)
        {
            var leaving = _party.Where(kv => kv.Value == guid).Select(kv => kv.Key).ToList();
            if ((_localGuid is not null && guid == _localGuid) || (_localName is { } me && leaving.Contains(me, StringComparer.Ordinal)))
            {
                ClearPartyLocked();
                return;
            }
            foreach (var name in leaving) _party.Remove(name);
        }
    }

    public void ClearParty()
    {
        lock (_lock) ClearPartyLocked();
    }

    private void ClearPartyLocked()
    {
        _party.Clear();
        _seenMembers.Clear();
        _partyFromGame = false;
        _seenHeuristicOff = false;
    }

    /// <summary>
    /// Le jeu présente parfois un joueur déjà présent dans la nouvelle zone juste <em>avant</em> de confirmer
    /// l'arrivée (réponse Join, vu en jeu : quelques millisecondes avant) : un joueur vu dans ce délai est gardé.
    /// </summary>
    public static readonly TimeSpan ZoneChangeGrace = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Arrivée dans une nouvelle zone (réponse Join) : les ids d'objets de l'ancienne zone ne veulent plus rien dire.
    /// On oublie l'annuaire des joueurs et les coups en attente, sinon un mob de la nouvelle zone pourrait hériter
    /// de l'id d'un joueur de l'ancienne. Les statistiques (par nom) sont conservées. Avec <paramref name="now"/>,
    /// les joueurs présentés dans les <see cref="ZoneChangeGrace"/> précédentes sont gardés : ils sont de la nouvelle zone.
    /// </summary>
    public void ChangeZone(DateTime? now = null)
    {
        lock (_lock)
        {
            foreach (var (id, info) in _players.ToList())
                if (now is null || info.SeenAt is not { } seen || now.Value - seen > ZoneChangeGrace)
                    _players.Remove(id);
            _pending.Clear();
            _localId = null;
        }
    }

    /// <param name="guid">Guid du personnage (hexa), pour reconnaître son propre départ du groupe.</param>
    /// <param name="guild">Guilde du joueur local (réponse Join), sinon celle déjà connue.</param>
    public void SetLocalPlayer(long objectId, string name, string? guid = null, string? guild = null)
    {
        lock (_lock)
        {
            if (_localId is { } previous && previous != objectId) _players.Remove(previous);
            _localId = objectId;
            if (_localName != name) _localGuid = null;
            _localName = name;
            _localGuid = guid ?? _localGuid;
            var knownGuild = string.IsNullOrEmpty(guild) ? _players.GetValueOrDefault(objectId)?.Guild : guild;
            _players[objectId] = new PlayerInfo(name, knownGuild);
            ReplayPendingLocked(objectId);
        }
    }

    /// <param name="seenAt">Heure de réception : voir <see cref="ChangeZone"/>.</param>
    public void RegisterPlayer(long objectId, string name, string? guild = null, DateTime? seenAt = null)
    {
        lock (_lock)
        {
            _players[objectId] = new PlayerInfo(name, string.IsNullOrEmpty(guild) ? null : guild, seenAt);
            ReplayPendingLocked(objectId);
        }
    }

    /// <summary>
    /// Changement de vie de <paramref name="targetId"/> causé par <paramref name="causerId"/> :
    /// négatif = dégâts, positif = soin. Compté comme infligé si l'auteur est un joueur connu,
    /// comme reçu si la cible est un joueur connu. Un auteur inconnu est mis en attente : s'il est identifié
    /// plus tard dans la même zone (il entre dans le champ de vision), ses coups lui sont rendus.
    /// </summary>
    public void RecordHealthChange(long targetId, long causerId, double healthChange, DateTime timestamp, int? spellIndex = null)
    {
        if (healthChange == 0 || double.IsNaN(healthChange) || double.IsInfinity(healthChange)) return;
        // Dégâts d'un joueur sur lui-même (sacrifice de vie…) : ni infligés ni reçus.
        if (healthChange < 0 && targetId == causerId) return;

        lock (_lock)
        {
            _sawHealthEvents = true;
            RecordLocked(targetId, causerId, healthChange, timestamp, spellIndex, replay: false);
        }
    }

    private void RecordLocked(long targetId, long causerId, double healthChange, DateTime timestamp, int? spellIndex, bool replay, bool targetAlreadyCounted = false)
    {
        {
            var causer = _players.GetValueOrDefault(causerId);
            var target = targetAlreadyCounted ? null : _players.GetValueOrDefault(targetId);
            if (causer is null && !replay) KeepPending(targetId, causerId, healthChange, timestamp, spellIndex, targetCounted: target is not null);
            if (causer is null && target is null) return;

            // Session PvP : coup entre deux joueurs connus (les mobs ne le sont jamais), l'un des deux du groupe.
            // Seulement quand l'auteur est connu : un coup en attente n'est compté qu'à son identification.
            if (causer is not null && _players.GetValueOrDefault(targetId) is { } targetPlayer && targetPlayer.Name != causer.Name)
            {
                var causerInParty = IsInPartyLocked(causer.Name);
                var targetInParty = IsInPartyLocked(targetPlayer.Name);
                if (causerInParty || targetInParty)
                    _pvp.RecordHit(causer.Name, causer.Guild, causerInParty, targetPlayer.Name, targetPlayer.Guild, targetInParty, healthChange, timestamp);
            }

            if (replay)
            {
                // Coup ancien : seulement s'il appartient au combat en cours (sinon il est déjà archivé).
                if (_fight.Start is { } start && timestamp < start) return;
            }
            else if (AutoResetAfter is { } idle && _fight.Last is { } last && timestamp - last > idle) ResetLocked();

            var fight = _fight;
            fight.Start ??= timestamp;
            if (fight.Last is null || timestamp > fight.Last) fight.Last = timestamp;
            var second = Math.Max(0, (int)(timestamp - fight.Start.Value).TotalSeconds);
            var amount = Math.Abs(healthChange);
            var heal = healthChange > 0;

            // Un soin compte quelle que soit la cible : alliés hors de vue du meter, mannequins de soin…
            if (causer is not null)
            {
                var totals = fight.TotalsFor(causer);
                var spell = totals.SpellFor(spellIndex ?? UnknownSpell);
                if (heal)
                {
                    totals.Heal += amount;
                    totals.HealHits++;
                    totals.MaxHeal = Math.Max(totals.MaxHeal, amount);
                    spell.Heal += amount;
                    spell.HealHits++;
                    spell.MaxHeal = Math.Max(spell.MaxHeal, amount);
                    Add(totals.HealTimeline, second, amount);
                }
                else
                {
                    totals.Damage += amount;
                    totals.Hits++;
                    totals.MaxHit = Math.Max(totals.MaxHit, amount);
                    spell.Damage += amount;
                    spell.Hits++;
                    spell.MaxHit = Math.Max(spell.MaxHit, amount);
                    Add(totals.DamageTimeline, second, amount);
                }
            }

            if (target is not null)
            {
                var totals = fight.TotalsFor(target);
                if (heal) totals.HealReceived += amount;
                else totals.DamageTaken += amount;
            }
        }
    }

    private void KeepPending(long targetId, long causerId, double healthChange, DateTime timestamp, int? spellIndex, bool targetCounted)
    {
        if (!_pending.TryGetValue(causerId, out var hits))
        {
            // Beaucoup de mobs (jamais identifiés) : on oublie l'auteur resté muet le plus longtemps, plutôt que de
            // ne plus rien garder pour un joueur qui arrive dans le champ de vision.
            if (_pending.Count >= MaxPendingEntities) _pending.Remove(_pending.MinBy(kv => kv.Value[^1].Timestamp).Key);
            _pending[causerId] = hits = new List<PendingHit>();
        }
        if (hits.Count >= MaxPendingHitsPerEntity) hits.RemoveAt(0);
        hits.Add(new PendingHit(targetId, healthChange, timestamp, spellIndex, targetCounted));
    }

    /// <summary>L'auteur <paramref name="objectId"/> vient d'être identifié : ses coups en attente lui sont attribués.</summary>
    private void ReplayPendingLocked(long objectId)
    {
        if (!_pending.Remove(objectId, out var hits)) return;
        foreach (var hit in hits)
            RecordLocked(hit.TargetId, objectId, hit.HealthChange, hit.Timestamp, hit.SpellIndex, replay: true, targetAlreadyCounted: hit.TargetCounted);
    }

    /// <summary>Fame gagnée par le joueur local (combat en cours + session), rangée par origine.</summary>
    public void RecordFame(double gained, DateTime timestamp, FameSource source = FameSource.Pve)
    {
        if (gained <= 0 || double.IsNaN(gained) || double.IsInfinity(gained)) return;
        lock (_lock)
        {
            _fight.Fame += gained;
            _sessionFame += gained;
            _sessionFameBySource[(int)source] += gained;
            _sessionFameStart ??= timestamp;
            if (source == FameSource.Pvp) _pvp.AddKillFame(gained, timestamp);
        }
    }

    /// <summary>Kill annoncé par le jeu : gardé dans la session PvP si le tueur ou la victime est du groupe.</summary>
    public void RecordKill(DateTime time, string killer, string? killerGuild, string victim, string? victimGuild)
    {
        if (string.IsNullOrWhiteSpace(killer) || string.IsNullOrWhiteSpace(victim)) return;
        lock (_lock)
        {
            _pvp.RecordKill(new KillRecord(time, killer, NullIfEmpty(killerGuild), victim, NullIfEmpty(victimGuild),
                IsInPartyLocked(killer), IsInPartyLocked(victim)));
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>Session PvP du groupe, tous combats confondus (pas remise à zéro par « Nouveau combat »).</summary>
    public PvpSnapshot PvpSession()
    {
        lock (_lock) return _pvp.Snapshot(_localName);
    }

    public void ResetPvpSession()
    {
        lock (_lock) _pvp = new PvpSession();
    }

    /// <summary>
    /// Change l'origine d'une fame déjà comptée (le total ne bouge pas) : la preuve d'un craft peut arriver juste
    /// après la fame. Sans effet au-delà de ce qui a été compté pour <paramref name="from"/> (remise à zéro entre-temps).
    /// </summary>
    public void ReclassifyFame(double amount, FameSource from, FameSource to)
    {
        lock (_lock)
        {
            if (from == FameSource.Pvp && to != FameSource.Pvp) _pvp.AddKillFame(-amount, DateTime.MinValue);
            var moved = Math.Min(amount, _sessionFameBySource[(int)from]);
            if (moved <= 0) return;
            _sessionFameBySource[(int)from] -= moved;
            _sessionFameBySource[(int)to] += moved;
        }
    }

    public FameStats Fame(DateTime now)
    {
        lock (_lock)
        {
            var window = _sessionFameStart is { } start ? now - start : TimeSpan.Zero;
            if (window < MinFameWindow) window = MinFameWindow;
            var perHour = _sessionFame > 0 ? _sessionFame / window.TotalHours : 0;
            var by = _sessionFameBySource;
            return new FameStats(_sessionFame, perHour, _fight.Fame,
                by[(int)FameSource.Pve], by[(int)FameSource.Pvp], by[(int)FameSource.Craft]);
        }
    }

    public void ResetSessionFame()
    {
        lock (_lock)
        {
            _sessionFame = 0;
            Array.Clear(_sessionFameBySource);
            _sessionFameStart = null;
        }
    }

    public void Reset()
    {
        lock (_lock) ResetLocked();
    }

    private void ResetLocked()
    {
        var detail = BuildDetail(_fight);
        if (!detail.IsEmpty)
        {
            _history.Insert(0, detail);
            if (_history.Count > HistorySize) _history.RemoveAt(_history.Count - 1);
        }
        _fight = new Fight();
    }

    /// <summary>Durée du combat : du premier au dernier événement, au moins 1 s pour éviter des DPS absurdes.</summary>
    /// <param name="partyOnly">Seulement le groupe (et soi-même) : parts et totaux calculés sur ces joueurs.</param>
    public MeterSnapshot Snapshot(MeterSort sort = MeterSort.Damage, bool onlyLocalPlayer = false, bool partyOnly = false)
    {
        lock (_lock)
        {
            var fight = _fight;
            if (fight.Start is null || fight.Last is null) return MeterSnapshot.Empty;

            var duration = fight.Last.Value - fight.Start.Value;
            var seconds = Math.Max(1.0, duration.TotalSeconds);

            var rows = fight.Totals
                .Where(kv => !onlyLocalPlayer || kv.Key == _localName)
                .Where(kv => !partyOnly || IsInPartyLocked(kv.Key))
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

    /// <summary>Instantané détaillé du combat en cours (tous les joueurs, sorts, courbes).</summary>
    public FightDetail CurrentDetail()
    {
        lock (_lock) return BuildDetail(_fight);
    }

    private FightDetail BuildDetail(Fight fight)
    {
        if (fight.Start is null || fight.Last is null)
            return fight.Fame > 0 ? FightDetail.Empty with { Id = fight.Id, Fame = fight.Fame } : FightDetail.Empty;

        var duration = fight.Last.Value - fight.Start.Value;
        var seconds = Math.Max(1.0, duration.TotalSeconds);
        var length = (int)duration.TotalSeconds + 1;
        var totalDamage = fight.Totals.Values.Sum(t => t.Damage);
        var totalHeal = fight.Totals.Values.Sum(t => t.Heal);

        var players = fight.Totals
            .Select(kv =>
            {
                var t = kv.Value;
                return new PlayerDetail(
                    kv.Key,
                    t.Guild,
                    kv.Key == _localName,
                    t.Damage,
                    t.Heal,
                    t.Damage / seconds,
                    t.Heal / seconds,
                    totalDamage > 0 ? t.Damage / totalDamage : 0,
                    totalHeal > 0 ? t.Heal / totalHeal : 0,
                    t.Hits,
                    t.MaxHit,
                    t.HealHits,
                    t.MaxHeal,
                    t.DamageTaken,
                    t.HealReceived,
                    t.Spells
                        .Select(s => new SpellStats(s.Key, s.Value.Damage, s.Value.Heal, s.Value.Hits, s.Value.HealHits, s.Value.MaxHit, s.Value.MaxHeal))
                        .OrderByDescending(s => s.Damage + s.Heal)
                        .ThenBy(s => s.SpellIndex)
                        .ToArray(),
                    Padded(t.DamageTimeline, length),
                    Padded(t.HealTimeline, length));
            })
            .OrderByDescending(p => p.Damage)
            .ThenByDescending(p => p.Heal)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .ToArray();

        return new FightDetail(fight.Id, fight.Start, duration, totalDamage, totalHeal, fight.Fame, players);
    }

    private static void Add(List<double> timeline, int second, double amount)
    {
        while (timeline.Count <= second) timeline.Add(0);
        timeline[second] += amount;
    }

    private static double[] Padded(List<double> timeline, int length)
    {
        var values = new double[Math.Max(length, timeline.Count)];
        timeline.CopyTo(values);
        return values;
    }

    private sealed record PlayerInfo(string Name, string? Guild, DateTime? SeenAt = null);

    private sealed record PendingHit(long TargetId, double HealthChange, DateTime Timestamp, int? SpellIndex, bool TargetCounted);

    private sealed class Fight
    {
        public readonly Guid Id = Guid.NewGuid();
        public readonly Dictionary<string, Totals> Totals = new(StringComparer.Ordinal);
        public DateTime? Start;
        public DateTime? Last;
        public double Fame;

        public Totals TotalsFor(PlayerInfo player)
        {
            if (!Totals.TryGetValue(player.Name, out var totals))
                Totals[player.Name] = totals = new Totals();
            totals.Guild = player.Guild ?? totals.Guild;
            return totals;
        }
    }

    private sealed class Totals
    {
        public double Damage;
        public double Heal;
        public int Hits;
        public int HealHits;
        public double MaxHit;
        public double MaxHeal;
        public double DamageTaken;
        public double HealReceived;
        public string? Guild;
        public readonly Dictionary<int, SpellTotals> Spells = new();
        public readonly List<double> DamageTimeline = new();
        public readonly List<double> HealTimeline = new();

        public SpellTotals SpellFor(int index)
        {
            if (!Spells.TryGetValue(index, out var spell)) Spells[index] = spell = new SpellTotals();
            return spell;
        }
    }

    private sealed class SpellTotals
    {
        public double Damage;
        public double Heal;
        public int Hits;
        public int HealHits;
        public double MaxHit;
        public double MaxHeal;
    }
}
