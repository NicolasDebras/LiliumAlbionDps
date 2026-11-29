using System.Text;

namespace AlbionDpsMeter.Core.Albion;

/// <summary>
/// Icônes du CDN officiel d'Albion (render.albiononline.com) et nom de leur fichier dans le cache disque.
/// Seuls des identifiants publics (ceux de spells.xml) sont envoyés.
/// </summary>
public static class IconUrls
{
    public const string RenderBase = "https://render.albiononline.com/v1";

    /// <summary>Icône d'un sort : <c>https://render.albiononline.com/v1/spell/{id}.png?size=64</c>.</summary>
    public static string SpellUrl(string id, int size = 64)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Identifiant de sort vide", nameof(id));
        return $"{RenderBase}/spell/{Uri.EscapeDataString(id)}.png?size={size}";
    }

    /// <summary>
    /// Nom de fichier sûr pour le cache : « spell_ID.png », les caractères interdits par Windows (et le point,
    /// pour éviter « .. ») remplacés par « _ ».
    /// </summary>
    public static string CacheFileName(string kind, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Identifiant vide", nameof(id));
        var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*', '.' }).ToHashSet();
        var sb = new StringBuilder(kind.Length + id.Length + 5).Append(kind).Append('_');
        foreach (var c in id) sb.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
        return sb.Append(".png").ToString();
    }
}
