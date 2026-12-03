using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Photon;
using static AlbionDpsMeter.Core.Albion.PhotonValues;

namespace AlbionDpsMeter.Core.Albion;

/// <summary>Traduit les messages Photon d'Albion en appels sur le <see cref="DamageMeter"/>.</summary>
public sealed class AlbionMessageRouter : IPhotonListener
{
    private readonly AlbionCodes _codes;
    private readonly DamageMeter _meter;
    private readonly Func<DateTime> _clock;
    private double? _lastTotalFame;

    /// <summary>Écart maximal entre la fame d'un craft et l'objet fabriqué (vu en jeu : même lot, même milliseconde).</summary>
    public static readonly TimeSpan CraftWindow = TimeSpan.FromSeconds(2);
    private DateTime? _lastCraftedItem;
    private readonly List<(double Amount, DateTime At)> _recentPlainFame = new();

    public AlbionMessageRouter(AlbionCodes codes, DamageMeter meter, Func<DateTime>? clock = null)
    {
        _codes = codes;
        _meter = meter;
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>Appelé pour chaque événement Albion (code, paramètres) : sert au mode diagnostic.</summary>
    public event Action<int, IReadOnlyDictionary<byte, object?>>? EventReceived;

    /// <summary>Requête d'opération du client (code Albion, paramètres) : mode diagnostic (craft, achats…).</summary>
    public event Action<int, IReadOnlyDictionary<byte, object?>>? RequestReceived;

    /// <summary>Réponse du serveur à une opération (code Albion, code retour, paramètres) : mode diagnostic.</summary>
    public event Action<int, short, IReadOnlyDictionary<byte, object?>>? ResponseReceived;

    /// <summary>Le joueur local a changé de zone (réponse Join).</summary>
    public event Action<string>? ZoneJoined;

    public void OnEvent(PhotonEvent message)
    {
        var p = message.Parameters;
        var code = (int?)AsLong(Get(p, _codes.EventCodeParameter)) ?? message.Code;
        EventReceived?.Invoke(code, p);

        if (code == _codes.HealthUpdateEvent) HandleHealthUpdate(p);
        else if (code == _codes.HealthUpdatesEvent) HandleHealthUpdates(p);
        else if (code == _codes.NewCharacterEvent) HandleNewCharacter(p);
        else if (code == _codes.UpdateFameEvent) HandleFame(p);
        else if (code == _codes.NewItemEvent) HandleNewItem(p);
        else if (code == _codes.KillEvent) HandleKill(p);
        else if (code == _codes.PartyJoinedEvent) HandlePartyJoined(p);
        else if (code == _codes.PartyPlayerJoinedEvent) HandlePartyPlayerJoined(p);
        else if (code == _codes.PartyPlayerLeftEvent) HandlePartyPlayerLeft(p);
        else if (code == _codes.PartyPlayerUpdatedEvent) HandlePartyPlayerUpdated(p);
        else if (code == _codes.PartyDisbandedEvent) _meter.ClearParty();
        else if (_codes.PartyMemberSeenEvents.Contains(code)) HandlePartyMemberSeen(p);
    }

    public void OnRequest(PhotonRequest message)
    {
        if (RequestReceived is not { } handler) return;
        var p = message.Parameters;
        handler((int?)AsLong(Get(p, _codes.OperationCodeParameter)) ?? message.Code, p);
    }

    public void OnResponse(PhotonResponse message)
    {
        var p = message.Parameters;
        var code = (int?)AsLong(Get(p, _codes.OperationCodeParameter)) ?? message.Code;
        ResponseReceived?.Invoke(code, message.ReturnCode, p);
        if (code != _codes.JoinOperation) return;

        var id = AsLong(Get(p, _codes.Join.ObjectId));
        if (id is null || Get(p, _codes.Join.Name) is not string name || name.Length == 0) return;
        _meter.ChangeZone(_clock()); // nouveaux ids d'objets : l'annuaire de l'ancienne zone est périmé
        _meter.SetLocalPlayer(id.Value, name, Guid(Get(p, _codes.Join.Guid)), Get(p, _codes.Join.Guild) as string);
        ZoneJoined?.Invoke(name);
    }

    private void HandleHealthUpdate(IReadOnlyDictionary<byte, object?> p)
    {
        var hp = _codes.HealthUpdate;
        var target = AsLong(Get(p, hp.TargetId));
        var change = AsDouble(Get(p, hp.HealthChange));
        var causer = AsLong(Get(p, hp.CauserId));
        if (target is null || change is null || causer is null) return;
        _meter.RecordHealthChange(target.Value, causer.Value, change.Value, _clock(), Spell(Get(p, hp.SpellIndex)));
    }

    private void HandleHealthUpdates(IReadOnlyDictionary<byte, object?> p)
    {
        var hp = _codes.HealthUpdate;
        var target = AsLong(Get(p, hp.TargetId));
        var changes = Get(p, hp.HealthChange);
        var causers = Get(p, hp.CauserId);
        var spells = Get(p, hp.SpellIndex);
        var count = Math.Min(ArrayLength(changes), ArrayLength(causers));
        if (target is null || count == 0)
        {
            HandleHealthUpdate(p); // pas des tableaux : même forme que l'événement simple
            return;
        }

        var now = _clock();
        for (var i = 0; i < count; i++)
        {
            var change = AsDouble(ElementAt(changes, i));
            var causer = AsLong(ElementAt(causers, i));
            if (change is not null && causer is not null)
                _meter.RecordHealthChange(target.Value, causer.Value, change.Value, now, Spell(spells is Array ? ElementAt(spells, i) : spells));
        }
    }

    /// <summary>Index de sort valide ou null (absent, négatif, type inattendu).</summary>
    private static int? Spell(object? value) =>
        AsLong(value) is { } index && index >= 0 && index <= int.MaxValue ? (int)index : null;

    private void HandleFame(IReadOnlyDictionary<byte, object?> p)
    {
        var f = _codes.Fame;
        var scale = f.Scale > 0 ? f.Scale : 1;
        if (AsLong(Get(p, f.ObjectId)) is { } id && _meter.LocalPlayerId is { } local && id != local) return;

        var total = AsDouble(Get(p, f.TotalFame)) / scale;
        // Gain réel, primes comprises (premium…) : vérifié en jeu, la fame totale augmente exactement de cette valeur.
        var sent = AsDouble(Get(p, f.FameGained)) / scale;
        var gained = sent;
        var previous = _lastTotalFame;
        if (gained is null && total is not null && previous is not null) gained = total - previous;
        if (total is not null) _lastTotalFame = total;
        if (gained is not { } value || value <= 0) return;

        // Gain annoncé qui n'est pas de la fame gagnée (vu en raid : 200 000 et 50 000 en début de session, sans le
        // drapeau 5, avec 7) : la fame totale du personnage n'augmente pas. Ni PvE, ni kill fame.
        if (sent is not null && Get(p, f.EarnedFlag) is null) return;
        if (sent is not null && total is not null && previous is not null && total == previous) return;

        var now = _clock();
        // PvE : fame de base et primes détaillées. Sans elles : kill fame, ou craft si l'objet fabriqué arrive avec.
        if (Get(p, f.BaseFame) is not null)
        {
            _meter.RecordFame(value, now, FameSource.Pve);
            return;
        }
        if (_lastCraftedItem is { } crafted && (now - crafted).Duration() <= CraftWindow)
        {
            _meter.RecordFame(value, now, FameSource.Craft);
            return;
        }
        _meter.RecordFame(value, now, FameSource.Pvp);
        _recentPlainFame.RemoveAll(x => now - x.At > CraftWindow);
        _recentPlainFame.Add((value, now));
    }

    /// <summary>
    /// Objet dont l'artisan est le joueur local : un craft vient d'avoir lieu. La fame sans détail reçue juste avant
    /// (même lot de messages) était donc celle du craft, pas une kill fame.
    /// </summary>
    private void HandleNewItem(IReadOnlyDictionary<byte, object?> p)
    {
        if (Get(p, _codes.NewItem.CrafterName) is not string crafter || crafter.Length == 0 || crafter != _meter.LocalPlayerName) return;
        var now = _clock();
        _lastCraftedItem = now;
        foreach (var (amount, at) in _recentPlainFame)
            if ((now - at).Duration() <= CraftWindow) _meter.ReclassifyFame(amount, FameSource.Pvp, FameSource.Craft);
        _recentPlainFame.Clear();
    }

    /// <summary>
    /// Composition complète du groupe. Si les noms ne sont pas à l'index prévu (patch du jeu), on prend
    /// le premier tableau de textes de l'événement.
    /// </summary>
    private void HandlePartyJoined(IReadOnlyDictionary<byte, object?> p)
    {
        var party = _codes.Party;
        var names = Names(Get(p, party.JoinedNames));
        if (names.Count == 0)
            names = p.OrderBy(kv => kv.Key).Select(kv => Names(kv.Value)).FirstOrDefault(n => n.Count > 0) ?? new List<string>();
        if (names.Count == 0) return;

        var guids = Guids(Get(p, party.JoinedGuids));
        var paired = guids.Count == names.Count;
        _meter.SetParty(names.Select((name, i) => (name, paired ? guids[i] : (string?)null)));
    }

    private void HandlePartyPlayerJoined(IReadOnlyDictionary<byte, object?> p)
    {
        var party = _codes.Party;
        if (Get(p, party.PlayerName) is string name && name.Length > 0)
            _meter.AddPartyMember(name, Guid(Get(p, party.PlayerGuid)));
    }

    private void HandlePartyPlayerLeft(IReadOnlyDictionary<byte, object?> p)
    {
        if (Guid(Get(p, _codes.Party.PlayerGuid)) is { } guid) _meter.RemovePartyMemberByGuid(guid);
    }

    /// <summary>Le jeu envoie ces mises à jour pour les membres : on retrouve un groupe formé avant le lancement.</summary>
    private void HandlePartyPlayerUpdated(IReadOnlyDictionary<byte, object?> p)
    {
        if (Get(p, _codes.Party.UpdatedName) is string name && name.Length > 0) _meter.AddPartyMember(name);
    }

    /// <summary>
    /// En PvE, le jeu envoie ces événements pour chaque membre du groupe présent dans la zone : on retrouve
    /// ainsi un groupe formé avant le lancement, sans le quitter ni changer de zone. En ZvZ ils citent tous les
    /// participants : voir <see cref="DamageMeter.AddSeenPartyMember"/>. Le joueur local n'y compte pas
    /// (il est toujours de son groupe) : sinon il suffirait de lui pour croire le groupe détecté.
    /// </summary>
    private void HandlePartyMemberSeen(IReadOnlyDictionary<byte, object?> p)
    {
        if (Get(p, _codes.Party.SeenName) is string name && name.Length > 0 && name != _meter.LocalPlayerName)
            _meter.AddSeenPartyMember(name);
    }

    private static string? Guid(object? value) => value is byte[] { Length: 16 } bytes ? Convert.ToHexString(bytes) : null;

    /// <summary>Guids d'un tableau d'octets concaténés (16 par joueur) ou d'un tableau de tableaux.</summary>
    private static List<string> Guids(object? value)
    {
        var guids = new List<string>();
        switch (value)
        {
            case byte[] bytes when bytes.Length > 0 && bytes.Length % 16 == 0:
                for (var i = 0; i < bytes.Length; i += 16) guids.Add(Convert.ToHexString(bytes, i, 16));
                break;
            case Array array:
                foreach (var item in array)
                    if (Guid(item) is { } guid) guids.Add(guid);
                break;
        }
        return guids;
    }

    private static List<string> Names(object? value) => value switch
    {
        string[] names => names.Where(n => !string.IsNullOrWhiteSpace(n)).ToList(),
        object[] items => items.OfType<string>().Where(n => !string.IsNullOrWhiteSpace(n)).ToList(),
        _ => new List<string>(),
    };

    private void HandleKill(IReadOnlyDictionary<byte, object?> p)
    {
        var k = _codes.Kill;
        if (Get(p, k.KillerName) is not string killer || Get(p, k.VictimName) is not string victim) return;
        _meter.RecordKill(_clock(), killer, Get(p, k.KillerGuild) as string, victim, Get(p, k.VictimGuild) as string);
    }

    private void HandleNewCharacter(IReadOnlyDictionary<byte, object?> p)
    {
        var nc = _codes.NewCharacter;
        var id = AsLong(Get(p, nc.ObjectId));
        if (id is null || Get(p, nc.Name) is not string name || name.Length == 0) return;
        _meter.RegisterPlayer(id.Value, name, Get(p, nc.Guild) as string, _clock());
    }
}
