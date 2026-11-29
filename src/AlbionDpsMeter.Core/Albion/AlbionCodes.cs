using System.Text.Json;
using System.Text.Json.Serialization;

namespace AlbionDpsMeter.Core.Albion;

/// <summary>
/// Codes d'événements / d'opérations et index de paramètres Albion.
/// Ils changent au gré des patchs du jeu : ils sont donc chargés depuis <c>albion-codes.json</c>
/// (à côté de l'exécutable) et modifiables sans recompiler. Le mode diagnostic de l'appli aide à les retrouver.
/// </summary>
public sealed class AlbionCodes
{
    /// <summary>Paramètre portant le vrai code d'événement Albion.</summary>
    public byte EventCodeParameter { get; set; } = 252;
    /// <summary>Paramètre portant le vrai code d'opération Albion.</summary>
    public byte OperationCodeParameter { get; set; } = 253;

    public int HealthUpdateEvent { get; set; } = 6;
    /// <summary>Variante groupée : chaque paramètre est un tableau (une entrée par changement de vie).</summary>
    public int HealthUpdatesEvent { get; set; } = 7;
    public int NewCharacterEvent { get; set; } = 29;
    /// <summary>Réponse à l'opération Join : arrivée dans une zone, donne l'id et le nom du joueur local.</summary>
    public int JoinOperation { get; set; } = 2;
    /// <summary>Fame gagnée par le joueur local (le jeu n'envoie pas celle des autres).</summary>
    public int UpdateFameEvent { get; set; } = 72;

    // Groupe (party) : composition du groupe, pour le filtre « Mon groupe ».
    /// <summary>On rejoint ou crée un groupe : liste complète des membres.</summary>
    public int PartyJoinedEvent { get; set; } = 212;
    public int PartyDisbandedEvent { get; set; } = 213;
    public int PartyPlayerJoinedEvent { get; set; } = 214;
    public int PartyPlayerLeftEvent { get; set; } = 216;
    /// <summary>Mise à jour d'un membre (nom en paramètre) : permet de retrouver un groupe déjà formé au lancement.</summary>
    public int PartyPlayerUpdatedEvent { get; set; } = 221;

    public HealthUpdateParams HealthUpdate { get; set; } = new();
    public NewCharacterParams NewCharacter { get; set; } = new();
    public JoinParams Join { get; set; } = new();
    public FameParams Fame { get; set; } = new();
    public PartyParams Party { get; set; } = new();

    public sealed class HealthUpdateParams
    {
        public byte TargetId { get; set; } = 0;
        public byte HealthChange { get; set; } = 2;
        public byte NewHealth { get; set; } = 3;
        public byte CauserId { get; set; } = 6;
        /// <summary>Index du sort dans spells.xml (ordre du fichier) : sert à la répartition par sort.</summary>
        public byte SpellIndex { get; set; } = 7;
    }

    public sealed class NewCharacterParams
    {
        public byte ObjectId { get; set; } = 0;
        public byte Name { get; set; } = 1;
        public byte Guild { get; set; } = 8;
    }

    public sealed class JoinParams
    {
        public byte ObjectId { get; set; } = 0;
        public byte Name { get; set; } = 2;
    }

    public sealed class FameParams
    {
        public byte ObjectId { get; set; } = 0;
        /// <summary>Fame totale du personnage : sert si le gain n'est pas transmis (différence entre deux valeurs).</summary>
        public byte TotalFame { get; set; } = 1;
        public byte FameGained { get; set; } = 2;
        /// <summary>Booléen « bonus premium » : +50 % sur la fame gagnée.</summary>
        public byte PremiumBonus { get; set; } = 5;
        /// <summary>Fame de sacoche (Satchel of Insight), ajoutée au gain.</summary>
        public byte SatchelFame { get; set; } = 10;
        /// <summary>Le jeu transmet la fame en virgule fixe : valeur reçue / Scale = fame affichée en jeu.</summary>
        public double Scale { get; set; } = 10000;
    }

    public sealed class PartyParams
    {
        /// <summary>PartyJoined : identifiants (guid, 16 octets) des membres, dans le même ordre que les noms.</summary>
        public byte JoinedGuids { get; set; } = 8;
        public byte JoinedNames { get; set; } = 9;
        /// <summary>PartyPlayerJoined / PartyPlayerLeft : guid du joueur.</summary>
        public byte PlayerGuid { get; set; } = 1;
        public byte PlayerName { get; set; } = 2;
        /// <summary>PartyPlayerUpdated : nom du membre.</summary>
        public byte UpdatedName { get; set; } = 0;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static AlbionCodes FromJson(string json) =>
        JsonSerializer.Deserialize<AlbionCodes>(json, JsonOptions) ?? new AlbionCodes();

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Charge le fichier ; s'il n'existe pas, l'écrit avec les valeurs par défaut.</summary>
    public static AlbionCodes LoadOrCreate(string path)
    {
        if (File.Exists(path)) return FromJson(File.ReadAllText(path));
        var codes = new AlbionCodes();
        File.WriteAllText(path, codes.ToJson());
        return codes;
    }
}
