using System.Windows;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.ViewModels;

/// <summary>Une ligne du classement. Réutilisée d'un rafraîchissement à l'autre pour éviter le scintillement.</summary>
public sealed class PlayerRowViewModel : ObservableObject
{
    private int _rank;
    private string _name = "";
    private string _amount = "";
    private string _perSecond = "";
    private string _share = "";
    private string _tooltip = "";
    private bool _isLocal;
    private bool _isHeal;
    private GridLength _bar = new(0, GridUnitType.Star);
    private GridLength _rest = new(1, GridUnitType.Star);

    public int Rank { get => _rank; private set => Set(ref _rank, value); }
    public string Name { get => _name; private set => Set(ref _name, value); }
    public string Amount { get => _amount; private set => Set(ref _amount, value); }
    public string PerSecond { get => _perSecond; private set => Set(ref _perSecond, value); }
    public string Share { get => _share; private set => Set(ref _share, value); }
    public string Tooltip { get => _tooltip; private set => Set(ref _tooltip, value); }
    public bool IsLocal { get => _isLocal; private set => Set(ref _isLocal, value); }
    public bool IsHeal { get => _isHeal; private set => Set(ref _isHeal, value); }
    /// <summary>Largeur relative de la barre (meilleur joueur = 100 %).</summary>
    public GridLength Bar { get => _bar; private set => Set(ref _bar, value); }
    public GridLength Rest { get => _rest; private set => Set(ref _rest, value); }

    public void Update(int rank, PlayerStats stats, MeterSort sort, double best)
    {
        var heal = sort == MeterSort.Heal;
        var amount = heal ? stats.Heal : stats.Damage;
        var fraction = best > 0 ? Math.Clamp(amount / best, 0, 1) : 0;

        Rank = rank;
        Name = stats.Name;
        IsLocal = stats.IsLocal;
        IsHeal = heal;
        Amount = MeterFormat.Compact(amount);
        PerSecond = MeterFormat.Compact(heal ? stats.Hps : stats.Dps) + "/s";
        Share = MeterFormat.Percent(heal ? stats.HealShare : stats.DamageShare);
        Tooltip = $"{stats.Name}{(stats.Guild is null ? "" : $" [{stats.Guild}]")}\n" +
                  $"Dégâts : {stats.Damage:N0} ({MeterFormat.Compact(stats.Dps)}/s)\n" +
                  $"Soins : {stats.Heal:N0} ({MeterFormat.Compact(stats.Hps)}/s)";
        Bar = new GridLength(fraction, GridUnitType.Star);
        Rest = new GridLength(1 - fraction, GridUnitType.Star);
    }
}
