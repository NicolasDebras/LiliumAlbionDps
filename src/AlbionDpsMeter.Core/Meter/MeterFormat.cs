using System.Globalization;
using System.Text;

namespace AlbionDpsMeter.Core.Meter;

/// <summary>Mise en forme des nombres et du résumé à coller sur Discord.</summary>
public static class MeterFormat
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>1234 → « 1,2k », 2500000 → « 2,5M », 850 → « 850 ».</summary>
    public static string Compact(double value)
    {
        var abs = Math.Abs(value);
        if (abs >= 1_000_000) return (value / 1_000_000).ToString("0.#", French) + "M";
        if (abs >= 1_000) return (value / 1_000).ToString("0.#", French) + "k";
        return Math.Round(value).ToString("0", French);
    }

    /// <summary>« 1:05 », « 12:00 », « 1:02:03 ».</summary>
    public static string Duration(TimeSpan duration) =>
        duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{(int)duration.TotalMinutes}:{duration.Seconds:00}";

    public static string Percent(double share) => Math.Round(share * 100).ToString("0", French) + " %";

    /// <summary>Résumé texte (bloc de code Discord), limité aux <paramref name="top"/> premiers.</summary>
    public static string Summary(MeterSnapshot snapshot, MeterSort sort, int top = 10)
    {
        var heal = sort == MeterSort.Heal;
        var sb = new StringBuilder();
        sb.Append(heal ? "💚 Soins" : "⚔️ Dégâts")
          .Append(" — ").Append(Duration(snapshot.Duration))
          .Append(" — total ").Append(Compact(heal ? snapshot.TotalHeal : snapshot.TotalDamage))
          .Append('\n');
        sb.Append("```\n");
        var rank = 1;
        foreach (var p in snapshot.Players.Take(top))
        {
            var amount = heal ? p.Heal : p.Damage;
            var perSecond = heal ? p.Hps : p.Dps;
            var share = heal ? p.HealShare : p.DamageShare;
            sb.Append(rank++.ToString().PadLeft(2)).Append(". ")
              .Append(p.Name.PadRight(16))
              .Append(Compact(amount).PadLeft(7))
              .Append("  ").Append((Compact(perSecond) + "/s").PadLeft(8))
              .Append("  ").Append(Percent(share).PadLeft(5))
              .Append('\n');
        }
        sb.Append("```");
        return sb.ToString();
    }
}
