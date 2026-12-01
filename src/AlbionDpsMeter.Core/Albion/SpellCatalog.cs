using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;

namespace AlbionDpsMeter.Core.Albion;

/// <summary>Un sort de spells.xml : <see cref="Index"/> = position dans le fichier, c'est ce que le jeu envoie.</summary>
public sealed record SpellEntry(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("fr")] string Fr,
    [property: JsonPropertyName("en")] string En);

/// <summary>Noms des sorts par index (fichier <c>spells.json</c> livré avec l'appli, généré par tools/SpellsGen).</summary>
public sealed class SpellCatalog
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly Dictionary<int, SpellEntry> _byIndex;
    /// <summary>Nom traduit par id de sort (premier rencontré) : sert à nommer les effets sans traduction.</summary>
    private readonly Dictionary<string, string> _translatedById = new(StringComparer.Ordinal);

    /// <summary>Entrées nulles ignorées ; index en double (fichier édité à la main) : la dernière l'emporte.</summary>
    public SpellCatalog(IEnumerable<SpellEntry?> entries)
    {
        _byIndex = new Dictionary<int, SpellEntry>();
        foreach (var entry in entries)
            if (entry is not null) _byIndex[entry.Index] = entry;
        foreach (var entry in _byIndex.Values.OrderBy(e => e.Index))
            if (Translated(entry) is { } name) _translatedById.TryAdd(entry.Id, name);
    }

    public static SpellCatalog Empty { get; } = new(Array.Empty<SpellEntry>());

    public int Count => _byIndex.Count;

    public SpellEntry? Find(int index) => _byIndex.GetValueOrDefault(index);

    /// <summary>
    /// Nom français (sinon anglais), « Sort #n » si inconnu, « Attaque auto » si le jeu n'envoie pas de sort (index
    /// négatif : attaques automatiques). Un effet que le jeu ne traduit pas (HOLYORB_EFFECT) prend le nom de son
    /// sort de base suivi de « (effet) », sinon son id rendu lisible.
    /// </summary>
    public string Name(int index)
    {
        if (index < 0) return "Attaque auto";
        if (Find(index) is not { } entry) return $"Sort #{index}";
        if (Translated(entry) is { } name) return name;
        return string.IsNullOrEmpty(entry.Id) ? $"Sort #{index}" : FromId(entry.Id);
    }

    /// <summary>Vrai nom (pas l'id recopié tel quel, ce que fait le jeu quand la traduction manque).</summary>
    private static string? Translated(SpellEntry entry)
    {
        foreach (var name in new[] { entry.Fr, entry.En })
            if (!string.IsNullOrWhiteSpace(name) && name != entry.Id) return name;
        return null;
    }

    private string FromId(string id)
    {
        // Sort de base : on retire les suffixes un par un (HOLYORB_EFFECT_PULSE → HOLYORB_EFFECT → HOLYORB).
        for (var cut = id.LastIndexOf('_'); cut > 0; cut = id.LastIndexOf('_', cut - 1))
            if (_translatedById.TryGetValue(id[..cut], out var baseName)) return $"{baseName} (effet)";

        var words = id.ToLowerInvariant().Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return id;
        var text = string.Join(' ', words);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    public static SpellCatalog FromJson(string json) =>
        new(JsonSerializer.Deserialize<List<SpellEntry?>>(json, Json) ?? new List<SpellEntry?>());

    public static string ToJson(IEnumerable<SpellEntry> entries) =>
        JsonSerializer.Serialize(entries, new JsonSerializerOptions
        {
            WriteIndented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });

    /// <summary>Fichier absent ou illisible : catalogue vide (les sorts s'affichent par numéro).</summary>
    public static SpellCatalog Load(string path)
    {
        try
        {
            return File.Exists(path) ? FromJson(File.ReadAllText(path)) : Empty;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return Empty;
        }
    }

    /// <summary>Même chose depuis un flux (ressource embarquée) ; null ou illisible → catalogue vide.</summary>
    public static SpellCatalog Load(Stream? stream)
    {
        if (stream is null) return Empty;
        try
        {
            using var reader = new StreamReader(stream);
            return FromJson(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return Empty;
        }
    }
}

/// <summary>Construit le catalogue depuis les fichiers du jeu (ao-bin-dumps) : spells.xml + localization.xml (TMX).</summary>
public static class SpellCatalogBuilder
{
    private static readonly HashSet<string> SpellElements = new(StringComparer.Ordinal) { "passivespell", "activespell", "togglespell" };

    private static XmlReaderSettings ReaderSettings => new()
    {
        DtdProcessing = DtdProcessing.Ignore,
        IgnoreComments = true,
        IgnoreWhitespace = true,
        XmlResolver = null,
    };

    /// <summary>
    /// Sorts dans l'ordre du document, tous types confondus : (index, id, tag de nom). Un sort actif qui contient
    /// un <c>&lt;channelingspell&gt;</c> direct (sort canalisé) occupe <b>deux</b> index d'affilée, comme dans le jeu
    /// (vérifié en jeu : sans ça, l'écart grandit au fil du fichier, ~55 vers l'index 3300).
    /// </summary>
    public static List<(int Index, string Id, string NameTag)> ReadSpells(TextReader spellsXml)
    {
        var spells = new List<(int, string, string)>();
        using var reader = XmlReader.Create(spellsXml, ReaderSettings);
        reader.MoveToContent(); // <spells>
        var depth = reader.Depth + 1;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth || !SpellElements.Contains(reader.LocalName)) continue;
            var id = reader.GetAttribute("uniquename") ?? "";
            var tag = reader.GetAttribute("namelocatag");
            var nameTag = string.IsNullOrEmpty(tag) ? $"@SPELLS_{id}" : tag;
            spells.Add((spells.Count, id, nameTag));
            if (reader.LocalName == "activespell" && HasChannelingChild(reader)) spells.Add((spells.Count, id, nameTag));
        }
        return spells;
    }

    /// <summary>L'élément courant a-t-il un enfant direct <c>channelingspell</c> ? Laisse le lecteur sur sa fin.</summary>
    private static bool HasChannelingChild(XmlReader reader)
    {
        if (reader.IsEmptyElement) return false;
        var found = false;
        using var subtree = reader.ReadSubtree();
        subtree.Read(); // l'élément lui-même
        while (subtree.Read())
            if (subtree.NodeType == XmlNodeType.Element && subtree.Depth == 1 && subtree.LocalName == "channelingspell")
                found = true;
        return found;
    }

    /// <summary>Textes FR / EN des tags demandés, lus en flux (le fichier fait des dizaines de Mo).</summary>
    public static Dictionary<string, (string? Fr, string? En)> ReadNames(TextReader localizationXml, IReadOnlySet<string> tags)
    {
        var names = new Dictionary<string, (string?, string?)>(StringComparer.Ordinal);
        using var reader = XmlReader.Create(localizationXml, ReaderSettings);
        while (reader.ReadToFollowing("tu"))
        {
            var tuid = reader.GetAttribute("tuid");
            if (tuid is null || !tags.Contains(tuid)) continue;

            string? fr = null, en = null;
            using var tu = reader.ReadSubtree();
            while (tu.ReadToFollowing("tuv"))
            {
                var lang = tu.GetAttribute("xml:lang") ?? tu.GetAttribute("lang");
                if (!tu.ReadToDescendant("seg")) continue;
                var text = tu.ReadElementContentAsString();
                if (lang == "FR-FR") fr = text;
                else if (lang == "EN-US") en = text;
            }
            names[tuid] = (fr, en);
        }
        return names;
    }

    /// <summary>Nom : français, sinon anglais, sinon identifiant du sort.</summary>
    public static List<SpellEntry> Build(TextReader spellsXml, TextReader localizationXml)
    {
        var spells = ReadSpells(spellsXml);
        return Combine(spells, ReadNames(localizationXml, spells.Select(s => s.NameTag).ToHashSet(StringComparer.Ordinal)));
    }

    public static List<SpellEntry> Combine(
        IEnumerable<(int Index, string Id, string NameTag)> spells,
        IReadOnlyDictionary<string, (string? Fr, string? En)> names)
    {
        return spells.Select(s =>
        {
            var (fr, en) = names.GetValueOrDefault(s.NameTag);
            var english = string.IsNullOrWhiteSpace(en) ? s.Id : en;
            return new SpellEntry(s.Index, s.Id, string.IsNullOrWhiteSpace(fr) ? english : fr, english);
        }).ToList();
    }
}
