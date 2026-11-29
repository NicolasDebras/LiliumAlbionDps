// Régénère src/AlbionDpsMeter.App/Data/spells.json (noms des sorts par index) après un patch du jeu.
// Source : fichiers du client extraits par ao-bin-dumps (spells.xml + localization.xml).
// Usage : dotnet run --project tools/SpellsGen [-- <fichier de sortie>]
using AlbionDpsMeter.Core.Albion;

const string Base = "https://raw.githubusercontent.com/ao-data/ao-bin-dumps/master";

var output = args.Length > 0
    ? args[0]
    : Path.Combine(FindRepoRoot(), "src", "AlbionDpsMeter.App", "Data", "spells.json");

using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("LiliumDpsMeter-SpellsGen");

Console.WriteLine("Téléchargement de spells.xml…");
using var spells = new StreamReader(await http.GetStreamAsync($"{Base}/spells.xml"));
var list = SpellCatalogBuilder.ReadSpells(spells);

Console.WriteLine($"{list.Count} sorts ; lecture des noms dans localization.xml…");
using var localization = new StreamReader(await http.GetStreamAsync($"{Base}/localization.xml"));
var names = SpellCatalogBuilder.ReadNames(localization, list.Select(s => s.NameTag).ToHashSet(StringComparer.Ordinal));
var entries = SpellCatalogBuilder.Combine(list, names);

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
await File.WriteAllTextAsync(output, SpellCatalog.ToJson(entries));
Console.WriteLine($"{entries.Count} sorts écrits dans {output} ({entries.Count(e => e.Fr != e.Id)} avec un nom)");

static string FindRepoRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "AlbionDpsMeter.sln"))) return dir.FullName;
    return Directory.GetCurrentDirectory();
}
