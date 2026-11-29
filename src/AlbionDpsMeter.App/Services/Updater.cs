using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using AlbionDpsMeter.Core.Update;

namespace AlbionDpsMeter.App.Services;

/// <summary>
/// Mise à jour depuis les Releases GitHub du dépôt (aucune donnée de jeu envoyée ; l'autre requête possible = icônes des sorts, en option).
/// Le zip est vérifié avec l'empreinte SHA-256 publiée par la CI, puis les fichiers sont remplacés (l'exe en cours est
/// renommé en .old) et l'appli redémarre.
/// </summary>
public sealed class Updater : IDisposable
{
    private const string DefaultLatestReleaseUrl = "https://api.github.com/repos/NicolasDebras/LiliumAlbionDps/releases/latest";
    private const string PublishedExeName = "LiliumDpsMeter.exe";

    /// <summary>Remplaçable par LILIUM_UPDATE_URL pour tester une Release locale.</summary>
    private static string LatestReleaseUrl =>
        Environment.GetEnvironmentVariable("LILIUM_UPDATE_URL") is { Length: > 0 } url ? url : DefaultLatestReleaseUrl;

    private readonly HttpClient _http;

    public Updater()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"LiliumDpsMeter/{Current}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static Version Current { get; } =
        UpdateLogic.Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));

    /// <summary>
    /// Vrai pour l'exe publié en un seul fichier (Location vide) : il peut se remplacer lui-même.
    /// En développement (dotnet run, bin/Debug), on propose seulement d'ouvrir la page de la Release.
    /// </summary>
    public static bool CanSelfUpdate =>
        string.IsNullOrEmpty(typeof(Updater).Assembly.Location) && Environment.ProcessPath is not null;

    public static string? AppDirectory => Environment.ProcessPath is { } exe ? Path.GetDirectoryName(exe) : null;

    /// <summary>Release plus récente que la version en cours, sinon null (y compris s'il n'y a encore aucune Release).</summary>
    public async Task<ReleaseInfo?> CheckAsync(CancellationToken cancellation = default)
    {
        using var response = await _http.GetAsync(LatestReleaseUrl, cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var release = UpdateLogic.ParseRelease(await response.Content.ReadAsStringAsync(cancellation));
        return release is not null && UpdateLogic.IsNewer(Current, release.Version) ? release : null;
    }

    /// <summary>Télécharge, vérifie et installe la Release à côté de l'exe en cours. Il reste à redémarrer.</summary>
    public async Task InstallAsync(ReleaseInfo release, IProgress<string> progress, CancellationToken cancellation = default)
    {
        if (!CanSelfUpdate || AppDirectory is not { } appDir || Environment.ProcessPath is not { } exe)
            throw new InvalidOperationException("Mise à jour automatique possible uniquement depuis l'exe publié.");
        var zipAsset = release.Asset(UpdateLogic.AssetName)
            ?? throw new InvalidOperationException($"La Release {release.Tag} ne contient pas {UpdateLogic.AssetName}.");
        var checksumAsset = release.Asset(UpdateLogic.ChecksumAssetName)
            ?? throw new InvalidOperationException($"La Release {release.Tag} n'a pas d'empreinte SHA-256 : installation refusée.");

        var work = Path.Combine(Path.GetTempPath(), $"LiliumDpsMeter-update-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        try
        {
            progress.Report($"Téléchargement de {release.Tag}…");
            var expected = UpdateLogic.ParseChecksum(await _http.GetStringAsync(checksumAsset.DownloadUrl, cancellation))
                ?? throw new InvalidOperationException("Empreinte SHA-256 illisible : installation refusée.");

            var zip = Path.Combine(work, UpdateLogic.AssetName);
            await using (var source = await _http.GetStreamAsync(zipAsset.DownloadUrl, cancellation))
            await using (var target = File.Create(zip))
                await source.CopyToAsync(target, cancellation);

            // Fichiers volumineux : hors du fil de l'interface.
            await Task.Run(() =>
            {
                progress.Report("Vérification…");
                if (!UpdateLogic.ChecksumMatches(zip, expected))
                    throw new InvalidOperationException("Le fichier téléchargé ne correspond pas à l'empreinte : installation refusée.");

                var extracted = Path.Combine(work, "files");
                ZipFile.ExtractToDirectory(zip, extracted); // refuse les chemins qui sortent du dossier
                var newExe = Path.Combine(extracted, PublishedExeName);
                if (!File.Exists(newExe))
                    throw new InvalidOperationException($"{PublishedExeName} absent du zip : installation refusée.");
                // Exe renommé par l'utilisateur (« LiliumDpsMeter (1).exe »…) : la nouvelle version garde ce nom.
                var exeName = Path.GetFileName(exe);
                if (!string.Equals(exeName, PublishedExeName, StringComparison.OrdinalIgnoreCase))
                    File.Move(newExe, Path.Combine(extracted, exeName));

                progress.Report("Installation…");
                UpdateLogic.ReplaceFiles(extracted, appDir);
            }, cancellation);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* dossier temporaire */ }
        }
    }

    /// <summary>Au démarrage : supprime les fichiers « .old » de la mise à jour précédente.</summary>
    public static void CleanupPreviousUpdate()
    {
        if (!CanSelfUpdate || AppDirectory is not { } dir) return;
        try { UpdateLogic.CleanupOldFiles(dir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppPaths.LogError(ex); }
    }

    public void Dispose() => _http.Dispose();
}
