using System.IO;

namespace AlbionDpsMeter.App.Services;

/// <summary>Fichiers de l'appli dans %APPDATA%\LiliumDpsMeter.</summary>
public static class AppPaths
{
    public static string Folder { get; } = CreateFolder();

    public static string Settings => Path.Combine(Folder, "settings.json");
    public static string Codes => Path.Combine(Folder, "albion-codes.json");
    /// <summary>Facultatif : remplace les noms de sorts embarqués (après un patch, sans attendre une nouvelle version).</summary>
    public static string Spells => Path.Combine(Folder, "spells.json");
    public static string Diagnostic => Path.Combine(Folder, "diagnostic.log");
    public static string Errors => Path.Combine(Folder, "errors.log");
    /// <summary>Cache des icônes de sorts (option « Icônes des sorts »).</summary>
    public static string Icons => Directory.CreateDirectory(Path.Combine(Folder, "icons")).FullName;

    private static string CreateFolder()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiliumDpsMeter");
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Au-delà, errors.log est mis de côté en errors.log.old : une erreur répétée à chaque paquet ne remplit pas le disque.</summary>
    private const long MaxErrorLogBytes = 1024 * 1024;
    private static readonly object ErrorLock = new();

    public static void LogError(Exception ex)
    {
        try
        {
            lock (ErrorLock)
            {
                var info = new FileInfo(Errors);
                if (info.Exists && info.Length > MaxErrorLogBytes) File.Move(Errors, Errors + ".old", overwrite: true);
                File.AppendAllText(Errors, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            }
        }
        catch
        {
            // journal au mieux
        }
    }
}
