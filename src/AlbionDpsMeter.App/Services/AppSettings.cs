using System.IO;
using System.Text.Json;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.Services;

/// <summary>Préférences de l'utilisateur, sauvegardées à la fermeture.</summary>
public sealed class AppSettings
{
    public double Left { get; set; } = 80;
    public double Top { get; set; } = 120;
    public double Width { get; set; } = 340;
    public double Height { get; set; } = 300;
    public double Opacity { get; set; } = 1.0;
    public bool Topmost { get; set; } = true;
    public MeterSort Sort { get; set; } = MeterSort.Damage;
    public bool OnlyMe { get; set; }
    public bool ResetOnZoneChange { get; set; }
    /// <summary>Secondes sans combat avant un nouveau combat automatique ; 0 = désactivé.</summary>
    public int AutoResetSeconds { get; set; }
    public bool Diagnostic { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.Settings))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings), Json) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex);
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(AppPaths.Settings, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex);
        }
    }
}
