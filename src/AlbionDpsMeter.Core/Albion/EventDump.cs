using System.Globalization;
using System.Text;

namespace AlbionDpsMeter.Core.Albion;

/// <summary>Représentation texte compacte d'un message Photon, pour le journal de diagnostic.</summary>
public static class EventDump
{
    private const int MaxArrayItems = 8;
    /// <summary>Tableaux d'octets courts (guids…) écrits en hexadécimal ; au-delà, seulement leur taille.</summary>
    private const int MaxHexBytes = 32;

    /// <summary>Événement (serveur → client).</summary>
    public static string Format(int code, IReadOnlyDictionary<byte, object?> parameters) => Format("event", code, parameters);

    /// <summary>Requête d'opération du client (craft, achat, déplacement…).</summary>
    public static string FormatRequest(int code, IReadOnlyDictionary<byte, object?> parameters) => Format("request", code, parameters);

    /// <summary>Réponse du serveur à une opération, avec son code retour (0 = succès).</summary>
    public static string FormatResponse(int code, short returnCode, IReadOnlyDictionary<byte, object?> parameters) =>
        Format(returnCode == 0 ? "response" : $"response(ret={returnCode})", code, parameters);

    private static string Format(string kind, int code, IReadOnlyDictionary<byte, object?> parameters)
    {
        var sb = new StringBuilder();
        sb.Append(kind).Append(' ').Append(code).Append(" {");
        var first = true;
        foreach (var (key, value) in parameters.OrderBy(kv => kv.Key))
        {
            sb.Append(first ? " " : ", ");
            first = false;
            sb.Append(key).Append('=');
            AppendValue(sb, value);
        }
        sb.Append(first ? "}" : " }");
        return sb.ToString();
    }

    private static void AppendValue(StringBuilder sb, object? value)
    {
        switch (value)
        {
            case null:
                sb.Append("null");
                break;
            case string s:
                sb.Append('"').Append(s).Append('"');
                break;
            case byte[] bytes:
                sb.Append("bytes[").Append(bytes.Length).Append(']');
                if (bytes.Length is > 0 and <= MaxHexBytes) sb.Append(':').Append(Convert.ToHexString(bytes));
                break;
            case bool b:
                sb.Append(b ? "true" : "false");
                break;
            case System.Collections.IDictionary map:
                sb.Append('{');
                var n = 0;
                foreach (System.Collections.DictionaryEntry entry in map)
                {
                    if (n == MaxArrayItems) { sb.Append(", …+").Append(map.Count - MaxArrayItems); break; }
                    if (n++ > 0) sb.Append(", ");
                    AppendValue(sb, entry.Key);
                    sb.Append(": ");
                    AppendValue(sb, entry.Value);
                }
                sb.Append('}');
                break;
            case Array array:
                sb.Append('[');
                for (var i = 0; i < Math.Min(array.Length, MaxArrayItems); i++)
                {
                    if (i > 0) sb.Append(", ");
                    AppendValue(sb, array.GetValue(i));
                }
                if (array.Length > MaxArrayItems) sb.Append(", …+").Append(array.Length - MaxArrayItems);
                sb.Append(']');
                break;
            case IFormattable f:
                sb.Append(f.ToString(null, CultureInfo.InvariantCulture)).Append(':').Append(TypeTag(value));
                break;
            default:
                sb.Append(value.GetType().Name);
                break;
        }
    }

    private static string TypeTag(object value) => value switch
    {
        byte => "b",
        short => "k",
        int => "i",
        long => "l",
        float => "f",
        double => "d",
        _ => value.GetType().Name,
    };
}
