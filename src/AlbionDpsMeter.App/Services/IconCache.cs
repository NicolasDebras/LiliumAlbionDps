using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AlbionDpsMeter.Core.Albion;

namespace AlbionDpsMeter.App.Services;

/// <summary>
/// Icônes des sorts (render.albiononline.com) : mémoire, puis disque (%APPDATA%\LiliumDpsMeter\icons), puis réseau.
/// Coupé (<see cref="Enabled"/> faux) : aucune requête, aucune icône. Une icône introuvable n'est pas redemandée
/// avant le prochain lancement.
/// </summary>
public sealed class IconCache : IDisposable
{
    private const int MaxParallelDownloads = 4;

    private readonly object _lock = new();
    private readonly Dictionary<string, ImageSource> _loaded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Action<ImageSource>>> _waiting = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _downloads = new(MaxParallelDownloads);
    private readonly HttpClient _http;

    public IconCache()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("LiliumDpsMeter");
    }

    public bool Enabled { get; set; }

    /// <summary>
    /// Icône du sort si elle est déjà chargée ; sinon null, et <paramref name="loaded"/> est appelé
    /// (sur le thread de l'interface) quand elle arrive.
    /// </summary>
    public ImageSource? Spell(string? id, Action<ImageSource> loaded)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(id)) return null;
        lock (_lock)
        {
            if (_loaded.TryGetValue(id, out var image)) return image;
            if (_failed.Contains(id)) return null;
            if (_waiting.TryGetValue(id, out var callbacks))
            {
                callbacks.Add(loaded);
                return null;
            }
            _waiting[id] = new List<Action<ImageSource>> { loaded };
        }
        _ = LoadAsync(id);
        return null;
    }

    private async Task LoadAsync(string id)
    {
        ImageSource? image = null;
        try
        {
            var file = Path.Combine(AppPaths.Icons, IconUrls.CacheFileName("spell", id));
            byte[]? bytes = File.Exists(file) ? await File.ReadAllBytesAsync(file) : null;
            if (bytes is null)
            {
                await _downloads.WaitAsync();
                try
                {
                    using var response = await _http.GetAsync(IconUrls.SpellUrl(id));
                    if (response.IsSuccessStatusCode) bytes = await response.Content.ReadAsByteArrayAsync();
                }
                finally
                {
                    _downloads.Release();
                }
                // Mise en cache seulement d'une image lisible : sinon un fichier abîmé bloquerait l'icône pour toujours.
                if (bytes is { Length: > 0 } && TryDecode(bytes) is { } fresh)
                {
                    image = fresh;
                    TryWrite(file, bytes);
                }
            }
            else
            {
                image = TryDecode(bytes);
                if (image is null) TryDelete(file); // cache abîmé (écriture coupée) : retéléchargé au prochain lancement
            }
        }
        catch (Exception ex)
        {
            // hors ligne, CDN indisponible, dossier inaccessible : on s'en passe pour cette session
            if (ex is not HttpRequestException and not TaskCanceledException) AppPaths.LogError(ex);
        }

        List<Action<ImageSource>> callbacks;
        lock (_lock)
        {
            if (image is null) _failed.Add(id);
            else _loaded[id] = image;
            _waiting.Remove(id, out var list);
            callbacks = list ?? new List<Action<ImageSource>>();
        }
        if (image is null || callbacks.Count == 0) return;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            foreach (var callback in callbacks) callback(image);
        });
    }

    private static BitmapImage? TryDecode(byte[] bytes)
    {
        try { return Decode(bytes); }
        catch (Exception) { return null; } // pas une image (page d'erreur du CDN, fichier tronqué…)
    }

    private static void TryWrite(string file, byte[] bytes)
    {
        try { File.WriteAllBytes(file, bytes); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { TryDelete(file); }
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static BitmapImage Decode(byte[] bytes)
    {
        var bitmap = new BitmapImage();
        using (var stream = new MemoryStream(bytes))
        {
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 64;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
        }
        bitmap.Freeze();
        return bitmap;
    }

    public void Dispose()
    {
        _http.Dispose();
        _downloads.Dispose();
    }
}
