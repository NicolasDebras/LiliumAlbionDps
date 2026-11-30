using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Photon;

namespace AlbionDpsMeter.Core.Tests;

/// <summary>Joueurs identifiés en retard (meter lancé en cours de zone, joueur qui entre dans le champ de vision).</summary>
public class IdentificationTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Hits_of_an_unknown_causer_are_given_back_when_identified()
    {
        var meter = new DamageMeter();
        meter.SetLocalPlayer(1, "Nico");
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.RecordHealthChange(100, 7, -300, T0.AddSeconds(1), spellIndex: 12); // Alice, pas encore vue
        meter.RecordHealthChange(1, 7, 50, T0.AddSeconds(2));                     // Alice soigne Nico
        Assert.Equal("Nico", Assert.Single(meter.Snapshot().Players).Name);
        Assert.Equal(2, meter.PendingHitCount);

        meter.RegisterPlayer(7, "Alice");

        var detail = meter.CurrentDetail();
        var alice = detail.Players.Single(p => p.Name == "Alice");
        Assert.Equal(300, alice.Damage);
        Assert.Equal(50, alice.Heal);
        Assert.Equal(12, alice.Spells.Single(s => s.Damage > 0).SpellIndex);
        Assert.Equal(new double[] { 0, 300, 0 }, alice.DamagePerSecond);
        // Le soin reçu par Nico était déjà compté : pas en double.
        Assert.Equal(50, detail.Players.Single(p => p.Name == "Nico").HealReceived);
        Assert.Equal(0, meter.PendingHitCount);
    }

    [Fact]
    public void Damage_taken_is_not_counted_twice_after_identification()
    {
        var meter = new DamageMeter();
        meter.SetLocalPlayer(1, "Nico");
        meter.RecordHealthChange(1, 7, -200, T0); // 7 inconnu tape Nico : reçu compté tout de suite
        Assert.Equal(200, meter.CurrentDetail().Players.Single().DamageTaken);

        meter.RegisterPlayer(7, "Duelliste");
        var detail = meter.CurrentDetail();
        Assert.Equal(200, detail.Players.Single(p => p.Name == "Nico").DamageTaken);
        Assert.Equal(200, detail.Players.Single(p => p.Name == "Duelliste").Damage);
    }

    [Fact]
    public void Target_identified_later_gets_its_damage_taken()
    {
        var meter = new DamageMeter();
        meter.RecordHealthChange(8, 7, -120, T0); // deux inconnus
        meter.RegisterPlayer(8, "Bob");
        meter.RegisterPlayer(7, "Alice");
        var detail = meter.CurrentDetail();
        Assert.Equal(120, detail.Players.Single(p => p.Name == "Alice").Damage);
        Assert.Equal(120, detail.Players.Single(p => p.Name == "Bob").DamageTaken);
    }

    [Fact]
    public void Pending_hits_from_an_archived_fight_are_dropped()
    {
        var meter = new DamageMeter();
        meter.SetLocalPlayer(1, "Nico");
        meter.RecordHealthChange(100, 7, -300, T0);
        meter.RecordHealthChange(100, 1, -100, T0);
        meter.Reset();
        meter.RecordHealthChange(100, 1, -100, T0.AddMinutes(2));
        meter.RegisterPlayer(7, "Alice");
        Assert.DoesNotContain(meter.CurrentDetail().Players, p => p.Name == "Alice");
    }

    [Fact]
    public void Zone_change_forgets_old_ids_and_pending_hits()
    {
        var meter = new DamageMeter();
        meter.SetLocalPlayer(1, "Nico");
        meter.RegisterPlayer(7, "Alice");
        meter.RecordHealthChange(100, 9, -500, T0); // inconnu de l'ancienne zone

        meter.ChangeZone();
        meter.SetLocalPlayer(2, "Nico");
        meter.RecordHealthChange(100, 7, -300, T0.AddSeconds(5)); // 7 = un mob dans la nouvelle zone
        meter.RegisterPlayer(9, "Bob");                            // 9 = quelqu'un d'autre ici

        var names = meter.CurrentDetail().Players.Select(p => p.Name).ToList();
        Assert.DoesNotContain("Alice", names);
        Assert.DoesNotContain("Bob", names);
        Assert.Equal("Nico", meter.LocalPlayerName);
    }

    [Fact]
    public void Player_presented_just_before_the_join_response_is_kept()
    {
        // Ordre vu en jeu : NewCharacter du joueur déjà dans la nouvelle zone, puis la réponse Join (même rafale).
        var now = T0;
        var codes = new AlbionCodes();
        var meter = new DamageMeter();
        var router = new AlbionMessageRouter(codes, meter, () => now);
        void NewCharacter(long id, string name) => router.OnEvent(new PhotonEvent(1, new Dictionary<byte, object?>
        {
            [codes.EventCodeParameter] = (short)codes.NewCharacterEvent,
            [codes.NewCharacter.ObjectId] = id,
            [codes.NewCharacter.Name] = name,
        }));
        void Join(long id) => router.OnResponse(new PhotonResponse(1, 0, null, new Dictionary<byte, object?>
        {
            [codes.OperationCodeParameter] = (short)codes.JoinOperation,
            [codes.Join.ObjectId] = id,
            [codes.Join.Name] = "Nico",
        }));

        Join(1);
        NewCharacter(5, "Ancien"); // vu dans l'ancienne zone, bien avant de la quitter
        now = T0.AddMinutes(2);
        NewCharacter(146, "Stg");  // déjà dans la nouvelle zone : présenté avant la confirmation
        now = now.AddMilliseconds(2);
        Join(202);
        now = now.AddMilliseconds(500);
        NewCharacter(248, "Coskko");

        meter.RecordHealthChange(900, 146, -300, now);
        meter.RecordHealthChange(900, 248, -200, now);
        meter.RecordHealthChange(900, 5, -100, now); // 5 = un mob de la nouvelle zone, plus « Ancien »

        var names = meter.Snapshot().Players.Select(p => p.Name).ToList();
        Assert.Equal(new[] { "Stg", "Coskko" }, names);
        Assert.Equal(1, meter.PendingHitCount);
    }

    [Fact]
    public void Needs_zone_change_until_local_player_is_known()
    {
        var meter = new DamageMeter();
        Assert.False(meter.NeedsZoneChange); // pas encore de combat
        meter.RecordHealthChange(100, 7, -10, T0);
        Assert.True(meter.NeedsZoneChange);
        meter.SetLocalPlayer(1, "Nico");
        Assert.False(meter.NeedsZoneChange);
    }

    [Fact]
    public void Pending_storage_is_bounded()
    {
        var meter = new DamageMeter();
        for (var id = 0; id < DamageMeter.MaxPendingEntities + 50; id++) meter.RecordHealthChange(1, 1000 + id, -1, T0);
        Assert.Equal(DamageMeter.MaxPendingEntities, meter.PendingHitCount);

        var one = new DamageMeter();
        for (var i = 0; i < DamageMeter.MaxPendingHitsPerEntity + 10; i++) one.RecordHealthChange(1, 7, -1, T0);
        Assert.Equal(DamageMeter.MaxPendingHitsPerEntity, one.PendingHitCount);
    }

    [Fact]
    public void Full_pending_list_forgets_the_quietest_author_not_the_newcomer()
    {
        // Une zone pleine de mobs ne doit pas empêcher de rendre ses coups à un joueur vu plus tard.
        var meter = new DamageMeter();
        for (var id = 0; id < DamageMeter.MaxPendingEntities; id++) meter.RecordHealthChange(1, 1000 + id, -1, T0);
        meter.RecordHealthChange(1, 7, -250, T0.AddSeconds(5));
        Assert.Equal(DamageMeter.MaxPendingEntities, meter.PendingHitCount);

        meter.RegisterPlayer(7, "Alice");
        Assert.Equal(250, Assert.Single(meter.Snapshot().Players).Damage);
    }

    [Fact]
    public void Join_response_starts_a_new_zone_in_the_router()
    {
        var codes = new AlbionCodes();
        var meter = new DamageMeter();
        var router = new AlbionMessageRouter(codes, meter, () => T0);
        meter.RegisterPlayer(7, "Alice");

        router.OnResponse(new PhotonResponse(1, 0, null, new Dictionary<byte, object?>
        {
            [codes.OperationCodeParameter] = (short)codes.JoinOperation, [0] = 42L, [2] = "Nico",
        }));
        meter.RecordHealthChange(100, 7, -100, T0); // ancien id d'Alice : plus valable

        Assert.Empty(meter.CurrentDetail().Players);
        Assert.Equal(42, meter.LocalPlayerId);
    }
}
