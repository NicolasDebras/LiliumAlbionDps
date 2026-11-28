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

    public AlbionMessageRouter(AlbionCodes codes, DamageMeter meter, Func<DateTime>? clock = null)
    {
        _codes = codes;
        _meter = meter;
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>Appelé pour chaque événement Albion (code, paramètres) : sert au mode diagnostic.</summary>
    public event Action<int, IReadOnlyDictionary<byte, object?>>? EventReceived;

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
    }

    public void OnRequest(PhotonRequest message) { }

    public void OnResponse(PhotonResponse message)
    {
        var p = message.Parameters;
        var code = (int?)AsLong(Get(p, _codes.OperationCodeParameter)) ?? message.Code;
        if (code != _codes.JoinOperation) return;

        var id = AsLong(Get(p, _codes.Join.ObjectId));
        if (id is null || Get(p, _codes.Join.Name) is not string name || name.Length == 0) return;
        _meter.SetLocalPlayer(id.Value, name);
        ZoneJoined?.Invoke(name);
    }

    private void HandleHealthUpdate(IReadOnlyDictionary<byte, object?> p)
    {
        var hp = _codes.HealthUpdate;
        var target = AsLong(Get(p, hp.TargetId));
        var change = AsDouble(Get(p, hp.HealthChange));
        var causer = AsLong(Get(p, hp.CauserId));
        if (target is null || change is null || causer is null) return;
        _meter.RecordHealthChange(target.Value, causer.Value, change.Value, _clock());
    }

    private void HandleHealthUpdates(IReadOnlyDictionary<byte, object?> p)
    {
        var hp = _codes.HealthUpdate;
        var target = AsLong(Get(p, hp.TargetId));
        var changes = Get(p, hp.HealthChange);
        var causers = Get(p, hp.CauserId);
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
                _meter.RecordHealthChange(target.Value, causer.Value, change.Value, now);
        }
    }

    private void HandleNewCharacter(IReadOnlyDictionary<byte, object?> p)
    {
        var nc = _codes.NewCharacter;
        var id = AsLong(Get(p, nc.ObjectId));
        if (id is null || Get(p, nc.Name) is not string name || name.Length == 0) return;
        _meter.RegisterPlayer(id.Value, name, Get(p, nc.Guild) as string);
    }
}
