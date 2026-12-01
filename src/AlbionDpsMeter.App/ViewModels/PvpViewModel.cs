using System.Collections.ObjectModel;
using System.Windows.Input;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.ViewModels;

/// <summary>Un membre du groupe dans le tableau de la session PvP (réutilisé d'un rafraîchissement à l'autre).</summary>
public sealed class PvpRowViewModel(string name) : ObservableObject
{
    private static readonly string[] AllProperties =
    {
        nameof(Guild), nameof(IsLocal), nameof(Kills), nameof(Deaths), nameof(Damage), nameof(DamageText),
        nameof(Dps), nameof(DpsText), nameof(Heal), nameof(HealText), nameof(Hps), nameof(HpsText),
        nameof(DamageTaken), nameof(DamageTakenText),
    };

    public string Name { get; } = name;
    public PvpPlayerStats Stats { get; private set; } = null!;

    public string Guild => Stats.Guild ?? "";
    public bool IsLocal => Stats.IsLocal;
    public int Kills => Stats.Kills;
    public int Deaths => Stats.Deaths;
    public double Damage => Stats.Damage;
    public string DamageText => MeterFormat.Compact(Stats.Damage);
    public double Dps => Stats.Dps;
    public string DpsText => MeterFormat.Compact(Stats.Dps);
    public double Heal => Stats.Heal;
    public string HealText => MeterFormat.Compact(Stats.Heal);
    public double Hps => Stats.Hps;
    public string HpsText => MeterFormat.Compact(Stats.Hps);
    public double DamageTaken => Stats.DamageTaken;
    public string DamageTakenText => MeterFormat.Compact(Stats.DamageTaken);

    public void Update(PvpPlayerStats stats)
    {
        if (Stats == stats) return; // record : égalité de valeurs, rien à redessiner
        Stats = stats;
        foreach (var property in AllProperties) Raise(property);
    }
}

/// <summary>Une ligne du fil des kills : « 21:29 BORDOM → Lilium122 ».</summary>
public sealed class KillRowViewModel(KillRecord kill)
{
    public string Time { get; } = kill.Time.ToLocalTime().ToString("HH:mm:ss");
    public string Killer { get; } = kill.Killer;
    public string KillerGuild { get; } = kill.KillerGuild ?? "";
    public string Victim { get; } = kill.Victim;
    public string VictimGuild { get; } = kill.VictimGuild ?? "";
    /// <summary>Un kill du groupe (le tueur en est) ; sinon une mort du groupe.</summary>
    public bool IsKill { get; } = kill.KillerInParty;
    public bool IsDeath { get; } = kill.VictimInParty;
}

/// <summary>Page principale, vue « Session PvP » : le groupe contre les joueurs, sur toute la soirée.</summary>
public sealed class PvpViewModel : ObservableObject
{
    private readonly DamageMeter _meter;
    private readonly Dictionary<string, PvpRowViewModel> _rowsByName = new(StringComparer.Ordinal);
    private KillRecord? _newestKill;
    private string _kills = "0";
    private string _deaths = "0";
    private string _killFame = "—";
    private string _activeTime = "0:00";
    private string _since = "—";
    private bool _isEmpty = true;

    public PvpViewModel(DamageMeter meter)
    {
        _meter = meter;
        ResetCommand = new RelayCommand(() =>
        {
            _meter.ResetPvpSession();
            Refresh();
        });
    }

    public ObservableCollection<PvpRowViewModel> Rows { get; } = new();
    public ObservableCollection<KillRowViewModel> Feed { get; } = new();
    public ICommand ResetCommand { get; }

    public string Kills { get => _kills; private set => Set(ref _kills, value); }
    public string Deaths { get => _deaths; private set => Set(ref _deaths, value); }
    public string KillFame { get => _killFame; private set => Set(ref _killFame, value); }
    /// <summary>Temps passé à se battre contre des joueurs (base du DPS).</summary>
    public string ActiveTime { get => _activeTime; private set => Set(ref _activeTime, value); }
    public string Since { get => _since; private set => Set(ref _since, value); }
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }

    public void Refresh()
    {
        var pvp = _meter.PvpSession();
        Kills = pvp.Kills.ToString();
        Deaths = pvp.Deaths.ToString();
        KillFame = pvp.KillFame > 0 ? MeterFormat.Compact(pvp.KillFame) : "—";
        ActiveTime = MeterFormat.Duration(pvp.ActiveTime);
        Since = pvp.Start is { } start ? start.ToLocalTime().ToString("HH:mm") : "—";
        IsEmpty = pvp.IsEmpty;

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stats in pvp.Players)
        {
            names.Add(stats.Name);
            if (!_rowsByName.TryGetValue(stats.Name, out var row))
            {
                _rowsByName[stats.Name] = row = new PvpRowViewModel(stats.Name);
                row.Update(stats);
                Rows.Add(row);
            }
            else row.Update(stats);
        }
        foreach (var gone in _rowsByName.Keys.Where(n => !names.Contains(n)).ToList())
        {
            Rows.Remove(_rowsByName[gone]);
            _rowsByName.Remove(gone);
        }

        // Le fil ne fait que grandir (plus récent d'abord) : on ne reconstruit que s'il a changé.
        var newest = pvp.Feed.Count > 0 ? pvp.Feed[0] : null;
        if (newest == _newestKill && Feed.Count == pvp.Feed.Count) return;
        _newestKill = newest;
        Feed.Clear();
        foreach (var kill in pvp.Feed) Feed.Add(new KillRowViewModel(kill));
    }

    /// <summary>Résumé à coller sur Discord ; null si la session est vide.</summary>
    public string? Summary()
    {
        var pvp = _meter.PvpSession();
        return pvp.IsEmpty ? null : MeterFormat.PvpSummary(pvp);
    }
}
