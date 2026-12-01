using System.IO;
using System.Text.Json;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.Services;

/// <summary>Préférences de l'utilisateur, sauvegardées à la fermeture.</summary>
public sealed class AppSettings
{
    /// <summary>Dernier mode utilisé : overlay compact (en jeu) ou page principale.</summary>
    public bool CompactMode { get; set; }
    /// <summary>Dernier personnage identifié : rappelé tant que le meter ne s'est pas encore identifié.</summary>
    public string? LastCharacter { get; set; }

    /// <summary>
    /// Version des réglages : 0 = fichier d'avant la migration (lu sans ce champ). Voir <see cref="Migrate"/>.
    /// </summary>
    public int SettingsVersion { get; set; }
    public const int CurrentVersion = 1;

    public const double DefaultMainWidth = 1400;
    public const double DefaultMainHeight = 860;

    // Page principale : null = centrée à la première ouverture.
    public double? MainLeft { get; set; }
    public double? MainTop { get; set; }
    public double MainWidth { get; set; } = DefaultMainWidth;
    public double MainHeight { get; set; } = DefaultMainHeight;
    public bool MainMaximized { get; set; }
    /// <summary>Page principale sur la session PvP du groupe plutôt que sur les combats.</summary>
    public bool ShowPvp { get; set; }

    // Mode compact (overlay).
    public double Left { get; set; } = 80;
    public double Top { get; set; } = 120;
    public double Width { get; set; } = 340;
    public double Height { get; set; } = 300;
    public double Opacity { get; set; } = 1.0;
    public bool Topmost { get; set; } = true;
    public MeterSort Sort { get; set; } = MeterSort.Damage;
    public bool OnlyMe { get; set; }
    /// <summary>N'afficher que les dégâts du groupe (et les siens). Activé par défaut.</summary>
    public bool PartyOnly { get; set; } = true;
    public bool ResetOnZoneChange { get; set; }
    /// <summary>Secondes sans combat avant un nouveau combat automatique ; 0 = désactivé.</summary>
    public int AutoResetSeconds { get; set; }
    public bool Diagnostic { get; set; }
    /// <summary>Recherche une nouvelle Release GitHub au démarrage.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Icônes des sorts depuis render.albiononline.com (activé par défaut, images mises en cache).</summary>
    public bool ShowIcons { get; set; } = true;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.Settings) &&
                JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings), Json) is { } saved)
            {
                saved.Migrate();
                return saved;
            }
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex);
        }
        return new AppSettings { SettingsVersion = CurrentVersion };
    }

    /// <summary>
    /// Réglages d'une version précédente. Version 1 : page principale plus grande (seulement si la taille était
    /// celle par défaut, 1120×680 : une taille choisie à la main est gardée) et icônes des sorts activées.
    /// </summary>
    public void Migrate()
    {
        if (SettingsVersion < 1)
        {
            if (MainWidth == 1120 && MainHeight == 680)
            {
                MainWidth = DefaultMainWidth;
                MainHeight = DefaultMainHeight;
            }
            ShowIcons = true;
        }
        SettingsVersion = CurrentVersion;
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
