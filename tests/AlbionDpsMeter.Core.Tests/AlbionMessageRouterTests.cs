using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

public class AlbionMessageRouterTests
{
    private static readonly DateTime T0 = new(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc);

    private readonly AlbionCodes _codes = new();
    private readonly DamageMeter _meter = new();
    private DateTime _now = T0;
    private readonly AlbionMessageRouter _router;

    public AlbionMessageRouterTests() => _router = new AlbionMessageRouter(_codes, _meter, () => _now);

    private PhotonEvent Event(int code, Dictionary<byte, object?> p)
    {
        p[_codes.EventCodeParameter] = (short)code;
        return new PhotonEvent(1, p);
    }

    [Fact]
    public void Join_response_sets_local_player()
    {
        string? zone = null;
        _router.ZoneJoined += name => zone = name;
        _router.OnResponse(new PhotonResponse(1, 0, null, new Dictionary<byte, object?>
        {
            [_codes.OperationCodeParameter] = (short)_codes.JoinOperation,
            [0] = 42L,
            [2] = "Nico",
        }));

        Assert.Equal("Nico", _meter.LocalPlayerName);
        Assert.Equal("Nico", zone);
    }

    [Fact]
    public void Other_responses_are_ignored()
    {
        _router.OnResponse(new PhotonResponse(1, 0, null, new Dictionary<byte, object?> { [253] = (short)99, [0] = 1L, [2] = "X" }));
        _router.OnResponse(new PhotonResponse(1, 0, null, new Dictionary<byte, object?> { [253] = (short)2, [0] = 1L }));
        _router.OnRequest(new PhotonRequest(1, new Dictionary<byte, object?>()));
        Assert.Null(_meter.LocalPlayerName);
    }

    [Fact]
    public void New_character_then_health_update_records_damage()
    {
        _router.OnEvent(Event(_codes.NewCharacterEvent, new() { [0] = (short)7, [1] = "Alice", [8] = "Lilium" }));
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [2] = -321.5f, [3] = 1000f, [6] = (short)7 }));
        _now = T0.AddSeconds(2);
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [2] = -78.5f, [6] = (byte)7 }));

        var alice = Assert.Single(_meter.Snapshot().Players);
        Assert.Equal("Alice", alice.Name);
        Assert.Equal("Lilium", alice.Guild);
        Assert.Equal(400, alice.Damage, 3);
        Assert.Equal(200, alice.Dps, 3);
    }

    [Fact]
    public void Batched_health_updates_use_arrays()
    {
        _meter.RegisterPlayer(7, "Alice");
        _meter.RegisterPlayer(8, "Bob");
        _router.OnEvent(Event(_codes.HealthUpdatesEvent, new()
        {
            [0] = 500L,
            [2] = new[] { -100f, -50f, -25f },
            [6] = new long[] { 7, 8, 999 },
        }));

        var snap = _meter.Snapshot();
        Assert.Equal(150, snap.TotalDamage);
        Assert.Equal(new[] { "Alice", "Bob" }, snap.Players.Select(p => p.Name));
    }

    [Fact]
    public void Batched_event_with_scalars_falls_back_to_single_update()
    {
        _meter.RegisterPlayer(7, "Alice");
        _router.OnEvent(Event(_codes.HealthUpdatesEvent, new() { [0] = 500L, [2] = -10f, [6] = 7 }));
        Assert.Equal(10, _meter.Snapshot().TotalDamage);
    }

    [Fact]
    public void Incomplete_events_are_ignored()
    {
        _meter.RegisterPlayer(7, "Alice");
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [6] = 7 }));
        _router.OnEvent(Event(_codes.HealthUpdateEvent, new() { [0] = 500, [2] = "x", [6] = 7 }));
        _router.OnEvent(Event(_codes.NewCharacterEvent, new() { [0] = 9 }));
        _router.OnEvent(Event(_codes.NewCharacterEvent, new() { [0] = 9, [1] = "" }));
        Assert.True(_meter.Snapshot().IsEmpty);
    }

    [Fact]
    public void Event_code_falls_back_to_photon_code_and_is_reported()
    {
        var seen = new List<int>();
        _router.EventReceived += (code, _) => seen.Add(code);
        _router.OnEvent(new PhotonEvent(55, new Dictionary<byte, object?>()));
        _router.OnEvent(Event(123, new()));
        Assert.Equal(new[] { 55, 123 }, seen);
    }

    [Fact]
    public void Full_pipeline_from_udp_bytes()
    {
        var parser = new PhotonPacketParser(_router);
        parser.ReceivePacket(PhotonBuilder.Packet(PhotonBuilder.Reliable(Photon18Builder.ResponseMessage(1, new Dictionary<byte, object?>
        {
            [253] = (short)_codes.JoinOperation, [0] = 42L, [2] = "Nico",
        }))));
        parser.ReceivePacket(PhotonBuilder.Packet(PhotonBuilder.Unreliable(Photon18Builder.EventMessage(1, new Dictionary<byte, object?>
        {
            [252] = (short)_codes.HealthUpdateEvent, [0] = 900L, [2] = -1234f, [6] = 42L,
        }))));

        var nico = Assert.Single(_meter.Snapshot().Players);
        Assert.True(nico.IsLocal);
        Assert.Equal(1234, nico.Damage);
    }

    [Fact]
    public void Codes_json_round_trip_and_custom_values()
    {
        var json = _codes.ToJson();
        Assert.Contains("HealthUpdateEvent", json);

        var custom = AlbionCodes.FromJson("""
            // commentaire autorisé
            { "healthUpdateEvent": 91, "healthUpdate": { "causerId": 9 }, }
            """);
        Assert.Equal(91, custom.HealthUpdateEvent);
        Assert.Equal(9, custom.HealthUpdate.CauserId);
        Assert.Equal(2, custom.HealthUpdate.HealthChange); // défaut conservé
        Assert.Equal(29, custom.NewCharacterEvent);
    }

    [Fact]
    public void Codes_file_is_created_with_defaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"albion-codes-{Guid.NewGuid():N}.json");
        try
        {
            Assert.Equal(6, AlbionCodes.LoadOrCreate(path).HealthUpdateEvent);
            Assert.True(File.Exists(path));
            File.WriteAllText(path, $$"""{ "Revision": {{AlbionCodes.CurrentRevision}}, "HealthUpdateEvent": 12 }""");
            Assert.Equal(12, AlbionCodes.LoadOrCreate(path).HealthUpdateEvent);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Codes_file_from_an_older_revision_is_replaced_and_backed_up()
    {
        var path = Path.Combine(Path.GetTempPath(), $"albion-codes-{Guid.NewGuid():N}.json");
        try
        {
            // Fichier écrit par une ancienne version : anciens codes de groupe, pas de révision.
            File.WriteAllText(path, """{ "PartyJoinedEvent": 212, "HealthUpdateEvent": 12 }""");
            var codes = AlbionCodes.LoadOrCreate(path);
            Assert.Equal(new AlbionCodes().PartyJoinedEvent, codes.PartyJoinedEvent);
            Assert.Equal(6, codes.HealthUpdateEvent);
            Assert.Contains("212", File.ReadAllText(path + ".bak"));
            Assert.Equal(AlbionCodes.CurrentRevision, AlbionCodes.FromJson(File.ReadAllText(path)).Revision);

            // Une fois à jour, le fichier n'est plus touché.
            File.WriteAllText(path, $$"""{ "Revision": {{AlbionCodes.CurrentRevision}}, "PartyJoinedEvent": 999 }""");
            Assert.Equal(999, AlbionCodes.LoadOrCreate(path).PartyJoinedEvent);
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void Photon_values_conversions()
    {
        Assert.Equal(5L, PhotonValues.AsLong((byte)5));
        Assert.Equal(5L, PhotonValues.AsLong(5.9f));
        Assert.Equal(5L, PhotonValues.AsLong(5.9d));
        Assert.Null(PhotonValues.AsLong("5"));
        Assert.Equal(3d, PhotonValues.AsDouble((short)3));
        Assert.Equal(3d, PhotonValues.AsDouble(3L));
        Assert.Null(PhotonValues.AsDouble(null));
        Assert.Null(PhotonValues.ElementAt(new[] { 1 }, 3));
        Assert.Null(PhotonValues.ElementAt(5, 0));
        Assert.Equal(0, PhotonValues.ArrayLength("abc"));
    }
}
