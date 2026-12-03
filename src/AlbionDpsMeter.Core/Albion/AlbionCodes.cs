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
    /// <summary>Fame gagnée par le joueur local (le jeu n'envoie pas celle des autres). Vérifié en jeu (novembre 2026).</summary>
    public int UpdateFameEvent { get; set; } = 82;
    /// <summary>
    /// Nouvel objet (équipement…) avec le nom de son artisan : envoyé avec la fame d'un craft, sert à la distinguer
    /// de la kill fame (même forme, sans fame de base). Vérifié en jeu (novembre 2026).
    /// </summary>
    public int NewItemEvent { get; set; } = 30;
    /// <summary>
    /// Un joueur en tue un autre (à portée du client) : victime, tueur et leurs guildes. Vérifié en ZvZ (novembre 2026).
    /// Le jeu n'envoie pas les assists.
    /// </summary>
    public int KillEvent { get; set; } = 164;

    /// <summary>
    /// Révision des valeurs par défaut. Un <c>albion-codes.json</c> d'une révision plus ancienne est remplacé
    /// (copie gardée en <c>.bak</c>) : sinon un fichier écrit par une ancienne version garderait des codes périmés.
    /// </summary>
    public int Revision { get; set; } = CurrentRevision;
    public const int CurrentRevision = 3;

    // Groupe (party) : composition du groupe, pour le filtre « Mon groupe ».
    // Vérifiés en jeu (novembre 2026) : 230 et 234. Les autres suivent le même décalage (+18) que ces deux-là.
    /// <summary>On rejoint ou crée un groupe : liste complète des membres.</summary>
    public int PartyJoinedEvent { get; set; } = 230;
    public int PartyDisbandedEvent { get; set; } = 231;
    public int PartyPlayerJoinedEvent { get; set; } = 232;
    /// <summary>Un membre quitte le groupe (guid) ; si c'est le joueur local, il n'a plus de groupe.</summary>
    public int PartyPlayerLeftEvent { get; set; } = 234;
    /// <summary>Mise à jour d'un membre (nom en paramètre) : permet de retrouver un groupe déjà formé au lancement.</summary>
    public int PartyPlayerUpdatedEvent { get; set; } = 239;

    /// <summary>
    /// Loot ramassé (objet ou argent, nom du ramasseur en <see cref="PartyParams.SeenName"/>) : en PvE, le jeu ne
    /// l'envoie que pour les membres du groupe. Le jeu ne renvoie pas la liste du groupe à un changement de zone :
    /// c'est ce qui permet de retrouver un groupe formé avant le lancement du meter. En ZvZ, il cite tous ceux qui
    /// pillent un corps à portée : voir <c>DamageMeter.AddSeenPartyMember</c>.
    /// </summary>
    public List<int> PartyMemberSeenEvents { get; set; } = [278];

    public HealthUpdateParams HealthUpdate { get; set; } = new();
    public NewCharacterParams NewCharacter { get; set; } = new();
    public JoinParams Join { get; set; } = new();
    public FameParams Fame { get; set; } = new();
    public PartyParams Party { get; set; } = new();
    public NewItemParams NewItem { get; set; } = new();
    public KillParams Kill { get; set; } = new();

    public sealed class NewItemParams
    {
        public byte CrafterName { get; set; } = 6;
    }

    public sealed class KillParams
    {
        public byte VictimName { get; set; } = 2;
        public byte VictimGuild { get; set; } = 3;
        public byte KillerName { get; set; } = 10;
        public byte KillerGuild { get; set; } = 11;
    }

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
        /// <summary>Guid du personnage (16 octets) : reconnaître son propre départ du groupe.</summary>
        public byte Guid { get; set; } = 1;
        public byte Name { get; set; } = 2;
        /// <summary>Guilde du joueur local (vide sans guilde). Vérifié en jeu (novembre 2026).</summary>
        public byte Guild { get; set; } = 58;
    }

    public sealed class FameParams
    {
        public byte ObjectId { get; set; } = 0;
        /// <summary>Fame totale du personnage : sert si le gain n'est pas transmis (différence entre deux valeurs).</summary>
        public byte TotalFame { get; set; } = 1;
        /// <summary>Gain, primes comprises (la fame totale augmente exactement de cette valeur).</summary>
        public byte FameGained { get; set; } = 2;
        /// <summary>
        /// Fame de base avant primes : présente seulement pour la fame PvE (mobs, coffres), avec les primes en 4 et 6.
        /// Absente pour la kill fame (PvP) et le craft. Vérifié en jeu (ZvZ et craft, novembre 2026).
        /// </summary>
        public byte BaseFame { get; set; } = 3;
        /// <summary>
        /// Présent sur toute fame gagnée (PvE, kill fame, craft). Absent sur une fame qui n'augmente pas la fame
        /// totale (paramètre 7 à la place, crédits ou tomes au début d'une session) : ignorée. Vérifié en raid (décembre 2026).
        /// </summary>
        public byte EarnedFlag { get; set; } = 5;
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
        /// <summary><see cref="PartyMemberSeenEvents"/> : nom du membre.</summary>
        public byte SeenName { get; set; } = 2;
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

    /// <summary>
    /// Charge le fichier ; s'il n'existe pas, ou s'il date d'une révision plus ancienne des valeurs par défaut,
    /// l'écrit avec les valeurs par défaut (l'ancien est gardé en <c>.bak</c>).
    /// </summary>
    public static AlbionCodes LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            var json = File.ReadAllText(path);
            var loaded = FromJson(json);
            if (FileRevision(json) >= CurrentRevision) return loaded;
            File.Copy(path, path + ".bak", overwrite: true);
        }
        var codes = new AlbionCodes();
        File.WriteAllText(path, codes.ToJson());
        return codes;
    }

    /// <summary>Révision écrite dans le fichier ; absente = fichier d'avant les révisions (0).</summary>
    private static int FileRevision(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        foreach (var property in doc.RootElement.EnumerateObject())
            if (property.Name.Equals(nameof(Revision), StringComparison.OrdinalIgnoreCase) && property.Value.TryGetInt32(out var revision))
                return revision;
        return 0;
    }
}
