using System.Security.Cryptography;
using System.Text.Json;

namespace AlbionDpsMeter.Core.Update;

public sealed record ReleaseAsset(string Name, string DownloadUrl);

/// <summary>Release GitHub (réponse de /releases/latest), réduite à ce qui sert à la mise à jour.</summary>
public sealed record ReleaseInfo(string Tag, Version Version, string PageUrl, string Notes, IReadOnlyList<ReleaseAsset> Assets)
{
    public ReleaseAsset? Asset(string name) =>
        Assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Logique pure de la mise à jour automatique : lecture de la Release, comparaison de versions,
/// vérification SHA-256 et remplacement des fichiers (l'exe en cours est renommé en .old, Windows le permet).
/// </summary>
public static class UpdateLogic
{
    public const string AssetName = "LiliumDpsMeter-win-x64.zip";
    public const string ChecksumAssetName = AssetName + ".sha256";
    public const string OldSuffix = ".old";
    /// <summary>Liste des « .old » créés par la dernière mise à jour : seuls ceux-là sont supprimés ensuite.</summary>
    public const string CleanupManifest = "LiliumDpsMeter.update-cleanup";

    /// <summary>« v1.2.3 », « 1.2 », « v1.2.3-beta » → 1.2.3 (suffixe ignoré) ; null si illisible.</summary>
    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var text = tag.Trim().TrimStart('v', 'V');
        var dash = text.IndexOfAny(new[] { '-', '+' });
        if (dash >= 0) text = text[..dash];
        return Version.TryParse(text, out var version) ? Normalize(version) : null;
    }

    /// <summary>Ramène à 3 composantes : 0.2.0.0 (version d'assembly) et 0.2.0 (tag) doivent être égales.</summary>
    public static Version Normalize(Version version) =>
        new(version.Major, Math.Max(0, version.Minor), Math.Max(0, version.Build));

    public static bool IsNewer(Version current, Version candidate) => Normalize(candidate) > Normalize(current);

    /// <summary>Réponse JSON de l'API GitHub → Release ; null si brouillon, pré-version ou tag illisible.</summary>
    public static ReleaseInfo? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (Bool(root, "draft") || Bool(root, "prerelease")) return null;

        var tag = Str(root, "tag_name");
        if (ParseVersion(tag) is not { } version) return null;

        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var a in list.EnumerateArray())
                if (Str(a, "name") is { Length: > 0 } name && Str(a, "browser_download_url") is { Length: > 0 } url)
                    assets.Add(new ReleaseAsset(name, url));

        return new ReleaseInfo(tag!, version, Str(root, "html_url") ?? "", Str(root, "body") ?? "", assets);
    }

    /// <summary>Contenu d'un fichier .sha256 (« hash » ou « hash  fichier ») → empreinte en minuscules, ou null.</summary>
    public static string? ParseChecksum(string text)
    {
        var token = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return token is { Length: 64 } && token.All(Uri.IsHexDigit) ? token.ToLowerInvariant() : null;
    }

    public static string Sha256(Stream stream) => Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();

    public static bool ChecksumMatches(string file, string expected)
    {
        using var stream = File.OpenRead(file);
        return string.Equals(Sha256(stream), expected, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Copie chaque fichier de <paramref name="sourceDir"/> dans <paramref name="targetDir"/>.
    /// Un fichier existant est d'abord renommé en « .old » (fonctionne aussi pour l'exe en cours d'exécution).
    /// En cas d'échec, les fichiers déjà remplacés sont restaurés avant de relancer l'exception.
    /// </summary>
    public static void ReplaceFiles(string sourceDir, string targetDir)
    {
        var done = new List<(string Target, string? Old)>();
        try
        {
            foreach (var source in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(targetDir, Path.GetRelativePath(sourceDir, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string? old = null;
                if (File.Exists(target))
                {
                    old = target + OldSuffix;
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(target, old);
                }
                done.Add((target, old));
                File.Copy(source, target);
            }

            var olds = done.Where(d => d.Old is not null).Select(d => Path.GetRelativePath(targetDir, d.Old!));
            File.WriteAllLines(Path.Combine(targetDir, CleanupManifest), olds);
        }
        catch
        {
            foreach (var (target, old) in Enumerable.Reverse(done))
            {
                try
                {
                    if (File.Exists(target)) File.Delete(target);
                    if (old is not null && File.Exists(old)) File.Move(old, target);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // au mieux : l'exception d'origine est plus utile
                }
            }
            throw;
        }
    }

    /// <summary>
    /// Au démarrage : supprime les « .old » listés dans le manifeste de la mise à jour précédente, et rien d'autre
    /// (l'exe peut vivre dans Téléchargements, à côté de fichiers qui ne sont pas à nous).
    /// Ceux encore verrouillés restent dans le manifeste pour le prochain lancement.
    /// </summary>
    public static int CleanupOldFiles(string dir)
    {
        var manifest = Path.Combine(dir, CleanupManifest);
        if (!File.Exists(manifest)) return 0;

        var root = Path.GetFullPath(dir) + Path.DirectorySeparatorChar;
        var removed = 0;
        var remaining = new List<string>();
        foreach (var line in File.ReadAllLines(manifest).Where(l => l.Trim().Length > 0))
        {
            var path = Path.GetFullPath(Path.Combine(dir, line.Trim()));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !path.EndsWith(OldSuffix, StringComparison.OrdinalIgnoreCase))
                continue; // ligne suspecte : jamais supprimée
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    removed++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                remaining.Add(line.Trim()); // encore utilisé : on réessaiera au prochain lancement
            }
        }

        if (remaining.Count == 0) File.Delete(manifest);
        else File.WriteAllLines(manifest, remaining);
        return removed;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
