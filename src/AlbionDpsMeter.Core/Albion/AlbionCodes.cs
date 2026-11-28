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

    public HealthUpdateParams HealthUpdate { get; set; } = new();
    public NewCharacterParams NewCharacter { get; set; } = new();
    public JoinParams Join { get; set; } = new();

    public sealed class HealthUpdateParams
    {
        public byte TargetId { get; set; } = 0;
        public byte HealthChange { get; set; } = 2;
        public byte NewHealth { get; set; } = 3;
        public byte CauserId { get; set; } = 6;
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
