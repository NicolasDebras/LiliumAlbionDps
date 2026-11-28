using System.Globalization;
using System.Text;

namespace AlbionDpsMeter.Core.Albion;

/// <summary>Représentation texte compacte d'un événement, pour le journal de diagnostic.</summary>
public static class EventDump
{
    private const int MaxArrayItems = 8;

    public static string Format(int code, IReadOnlyDictionary<byte, object?> parameters)
    {
        var sb = new StringBuilder();
        sb.Append("event ").Append(code).Append(" {");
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
