using System.Windows;
using System.Windows.Media;
using AlbionDpsMeter.App.Services;
using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.ViewModels;

/// <summary>Une ligne de la répartition par sort du joueur sélectionné.</summary>
public sealed class SpellRowViewModel : ObservableObject
{
    private string _name = "";
    private string _amount = "";
    private string _share = "";
    private string _hits = "";
    private string _average = "";
    private string _max = "";
    private string _tooltip = "";
    private bool _isHeal;
    private GridLength _bar = new(0, GridUnitType.Star);
    private GridLength _rest = new(1, GridUnitType.Star);
    private ImageSource? _icon;
    private string? _iconId;
    private bool _showIcon;

    public string Name { get => _name; private set => Set(ref _name, value); }
    public string Amount { get => _amount; private set => Set(ref _amount, value); }
    public string Share { get => _share; private set => Set(ref _share, value); }
    public string Hits { get => _hits; private set => Set(ref _hits, value); }
    public string Average { get => _average; private set => Set(ref _average, value); }
    public string Max { get => _max; private set => Set(ref _max, value); }
    public string Tooltip { get => _tooltip; private set => Set(ref _tooltip, value); }
    public bool IsHeal { get => _isHeal; private set => Set(ref _isHeal, value); }
    public GridLength Bar { get => _bar; private set => Set(ref _bar, value); }
    public GridLength Rest { get => _rest; private set => Set(ref _rest, value); }
    /// <summary>Icône du sort (option « Icônes des sorts ») ; null = emplacement neutre.</summary>
    public ImageSource? Icon { get => _icon; private set => Set(ref _icon, value); }
    /// <summary>Option activée : la colonne d'icône est affichée (emplacement neutre tant que l'icône manque).</summary>
    public bool ShowIcon { get => _showIcon; private set => Set(ref _showIcon, value); }

    public void Update(SpellStats spell, bool heal, double total, double best, SpellCatalog catalog, IconCache? icons = null)
    {
        // Les lignes sont réutilisées par position : l'icône qui arrive doit encore correspondre au sort affiché.
        ShowIcon = icons is { Enabled: true };
        var iconId = ShowIcon ? catalog.Find(spell.SpellIndex)?.Id : null;
        _iconId = iconId;
        Icon = iconId is null ? null : icons!.Spell(iconId, image =>
        {
            if (_iconId == iconId) Icon = image;
        });

        var amount = heal ? spell.Heal : spell.Damage;
        var hits = heal ? spell.HealHits : spell.Hits;
        var fraction = best > 0 ? Math.Clamp(amount / best, 0, 1) : 0;

        Name = catalog.Name(spell.SpellIndex);
        IsHeal = heal;
        Amount = MeterFormat.Compact(amount);
        Share = MeterFormat.Percent(total > 0 ? amount / total : 0);
        Hits = hits.ToString();
        Average = MeterFormat.Compact(hits > 0 ? amount / hits : 0);
        Max = MeterFormat.Compact(heal ? spell.MaxHeal : spell.MaxHit);
        Tooltip = catalog.Find(spell.SpellIndex) is { } entry
            ? $"{entry.Fr}\n{entry.En} · {entry.Id} · #{entry.Index}"
            : spell.SpellIndex < 0 ? "Attaque automatique : le jeu n'envoie pas de sort pour ces coups" : $"Sort #{spell.SpellIndex} absent de spells.json";
        Bar = new GridLength(fraction, GridUnitType.Star);
        Rest = new GridLength(1 - fraction, GridUnitType.Star);
    }
}
