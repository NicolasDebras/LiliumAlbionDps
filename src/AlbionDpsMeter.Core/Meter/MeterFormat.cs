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

    /// <summary>« PvE 95,6k · Kill 68,6k · Craft 1,2k », sans les origines à zéro ; vide si aucune fame.</summary>
    public static string FameBreakdown(FameStats fame) => string.Join(" · ",
        new[] { ("PvE", fame.Pve), ("Kill", fame.Pvp), ("Craft", fame.Craft) }
            .Where(x => x.Item2 > 0).Select(x => $"{x.Item1} {Compact(x.Item2)}"));

    /// <summary>« 1:05 », « 12:00 », « 1:02:03 ».</summary>
    public static string Duration(TimeSpan duration) =>
        duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{(int)duration.TotalMinutes}:{duration.Seconds:00}";

    public static string Percent(double share) => Math.Round(share * 100).ToString("0", French) + " %";

    /// <summary>Moyenne glissante sur les <paramref name="window"/> dernières secondes (courbe DPS lisible).</summary>
    public static double[] Smooth(IReadOnlyList<double> perSecond, int window = 5)
    {
        window = Math.Max(1, window);
        var result = new double[perSecond.Count];
        var sum = 0.0;
        for (var i = 0; i < perSecond.Count; i++)
        {
            sum += perSecond[i];
            if (i >= window) sum -= perSecond[i - window];
            result[i] = sum / Math.Min(i + 1, window);
        }
        return result;
    }

    /// <summary>
    /// Fréquence de mise à jour des courbes : 0,5 s pour un combat court, jusqu'à 5 s pour un long combat (sur 3 h,
    /// une seconde fait moins d'un pixel : redessiner deux fois par seconde ne montre rien de plus et fait ramer).
    /// </summary>
    public static TimeSpan ChartRefreshInterval(TimeSpan fightDuration) =>
        TimeSpan.FromSeconds(Math.Clamp(fightDuration.TotalSeconds / 600, 0.5, 5));

    /// <summary>
    /// Réduit une courbe à <paramref name="buckets"/> points au plus, en gardant le maximum de chaque tranche :
    /// les pics restent visibles. Un combat de 3 h (≈ 12 000 secondes) ne se dessine plus point par point sur
    /// quelques centaines de pixels (le graphique ramait en fin de raid). Inchangée si elle est déjà assez courte.
    /// </summary>
    public static IReadOnlyList<double> Decimate(IReadOnlyList<double> values, int buckets)
    {
        if (buckets < 2 || values.Count <= buckets) return values;
        var result = new double[buckets];
        for (var b = 0; b < buckets; b++)
        {
            var start = (int)((long)b * values.Count / buckets);
            var end = Math.Max(start + 1, (int)((long)(b + 1) * values.Count / buckets));
            var max = values[start];
            for (var i = start + 1; i < end; i++)
                if (values[i] > max) max = values[i];
            result[b] = max;
        }
        return result;
    }

    /// <summary>Haut d'axe lisible, arrondi vers le haut : 1, 2, 2,5, 5 × 10ⁿ (0 si rien à afficher).</summary>
    public static double NiceCeiling(double value)
    {
        if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value)) return 0;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
        foreach (var step in new[] { 1, 2, 2.5, 5 })
            if (step * magnitude >= value * (1 - 1e-12)) return step * magnitude;
        return 10 * magnitude;
    }

    /// <summary>
    /// Nombre d'intervalles de l'axe pour un sommet donné par <see cref="NiceCeiling"/>, pour des graduations rondes :
    /// 2 500 → 5 (pas de 500), 2 000 → 4 (500), 5 000 → 5 (1 000), 1 000 → 4 (250).
    /// </summary>
    public static int AxisDivisions(double top)
    {
        if (top <= 0 || double.IsNaN(top) || double.IsInfinity(top)) return 4;
        var leading = top / Math.Pow(10, Math.Floor(Math.Log10(top)));
        return Math.Abs(leading - 2.5) < 1e-9 || Math.Abs(leading - 5) < 1e-9 ? 5 : 4;
    }

    /// <summary>Libellé d'un combat de l'historique : « 20:14 · 1:32 · 1,2M » (heure locale, durée, dégâts).</summary>
    public static string FightLabel(FightDetail fight)
    {
        var start = fight.Start is { } s ? s.ToLocalTime().ToString("HH:mm", French) : "—";
        var label = $"{start} · {Duration(fight.Duration)} · {Compact(fight.TotalDamage)}";
        return fight.Fame > 0 ? $"{label} · {Compact(fight.Fame)} fame" : label;
    }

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

    /// <summary>Résumé Discord de la session PvP du groupe : K/M, dégâts sur joueurs, soins.</summary>
    public static string PvpSummary(PvpSnapshot pvp, int top = 10)
    {
        var sb = new StringBuilder();
        sb.Append("🗡️ Session PvP — ").Append(pvp.Kills).Append(" kills / ").Append(pvp.Deaths).Append(" morts")
          .Append(" — ").Append(Duration(pvp.ActiveTime)).Append(" de combat");
        if (pvp.KillFame > 0) sb.Append(" — ").Append(Compact(pvp.KillFame)).Append(" kill fame");
        sb.Append('\n').Append("```\n");
        var rank = 1;
        foreach (var p in pvp.Players.Take(top))
        {
            sb.Append(rank++.ToString().PadLeft(2)).Append(". ")
              .Append(p.Name.PadRight(16))
              .Append($"{p.Kills}/{p.Deaths}".PadLeft(6))
              .Append("  ").Append(Compact(p.Damage).PadLeft(7))
              .Append("  ").Append((Compact(p.Dps) + "/s").PadLeft(8))
              .Append("  soins ").Append(Compact(p.Heal).PadLeft(6))
              .Append('\n');
        }
        sb.Append("```");
        return sb.ToString();
    }
}
