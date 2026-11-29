using System.Windows.Input;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.ViewModels;

/// <summary>
/// Une ligne du tableau de la page principale. Les propriétés numériques servent au tri (SortMemberPath),
/// les « …Text » à l'affichage. Réutilisée d'un rafraîchissement à l'autre pour garder tri et sélection.
/// </summary>
public sealed class DetailRowViewModel : ObservableObject
{
    private static readonly string[] AllProperties =
    {
        nameof(Rank), nameof(Guild), nameof(IsLocal), nameof(IsInParty), nameof(PartyMark), nameof(PartyMenuText),
        nameof(Damage), nameof(DamageText), nameof(Dps), nameof(DpsText), nameof(DamageShare), nameof(DamageShareText),
        nameof(Heal), nameof(HealText), nameof(Hps), nameof(HpsText), nameof(HealShare), nameof(HealShareText),
        nameof(DamageTaken), nameof(DamageTakenText), nameof(HealReceived), nameof(HealReceivedText),
        nameof(Hits), nameof(MaxHit), nameof(MaxHitText), nameof(AverageHit), nameof(AverageHitText),
    };

    public DetailRowViewModel(string name, Action<DetailRowViewModel> toggleParty)
    {
        Name = name;
        TogglePartyCommand = new RelayCommand(() => toggleParty(this));
    }

    /// <summary>Clic droit sur la ligne : ajouter au groupe ou en retirer (quand le jeu ne l'a pas signalé).</summary>
    public ICommand TogglePartyCommand { get; }
    public bool IsInParty { get; private set; }
    public string PartyMark => IsInParty ? "●" : "";
    public string PartyMenuText => IsLocal ? "Vous faites toujours partie de votre groupe"
        : IsInParty ? $"Retirer {Name} de mon groupe" : $"Ajouter {Name} à mon groupe";

    public string Name { get; }
    public PlayerDetail Detail { get; private set; } = null!;
    public int Rank { get; private set; }

    public string Guild => Detail.Guild ?? "";
    public bool IsLocal => Detail.IsLocal;

    public double Damage => Detail.Damage;
    public string DamageText => MeterFormat.Compact(Detail.Damage);
    public double Dps => Detail.Dps;
    public string DpsText => MeterFormat.Compact(Detail.Dps);
    public double DamageShare => Detail.DamageShare;
    public string DamageShareText => MeterFormat.Percent(Detail.DamageShare);

    public double Heal => Detail.Heal;
    public string HealText => MeterFormat.Compact(Detail.Heal);
    public double Hps => Detail.Hps;
    public string HpsText => MeterFormat.Compact(Detail.Hps);
    public double HealShare => Detail.HealShare;
    public string HealShareText => MeterFormat.Percent(Detail.HealShare);

    public double DamageTaken => Detail.DamageTaken;
    public string DamageTakenText => MeterFormat.Compact(Detail.DamageTaken);
    public double HealReceived => Detail.HealReceived;
    public string HealReceivedText => MeterFormat.Compact(Detail.HealReceived);

    public int Hits => Detail.Hits;
    public double MaxHit => Detail.MaxHit;
    public string MaxHitText => MeterFormat.Compact(Detail.MaxHit);
    public double AverageHit => Detail.AverageHit;
    public string AverageHitText => MeterFormat.Compact(Detail.AverageHit);

    public void Update(int rank, PlayerDetail detail, bool inParty)
    {
        var changed = !ReferenceEquals(Detail, detail) || Rank != rank || IsInParty != inParty;
        Detail = detail;
        Rank = rank;
        IsInParty = inParty;
        if (!changed) return;
        foreach (var name in AllProperties) Raise(name);
    }
}
