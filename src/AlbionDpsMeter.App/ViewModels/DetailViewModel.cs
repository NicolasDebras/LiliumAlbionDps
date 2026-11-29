using System.Collections.ObjectModel;
using System.Windows.Input;
using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.ViewModels;

/// <summary>Un combat dans la liste de gauche : le combat en cours (Fight = null) ou un combat archivé.</summary>
public sealed class FightOptionViewModel(FightDetail? fight, string label)
{
    public FightDetail? Fight { get; } = fight;
    public string Label { get; } = label;
    public bool IsCurrent => Fight is null;
}

/// <summary>Page principale : tableau complet, sorts et courbe du joueur sélectionné, historique, fame.</summary>
public sealed class DetailViewModel : ObservableObject
{
    private readonly DamageMeter _meter;
    private readonly SpellCatalog _catalog;
    private readonly Dictionary<string, DetailRowViewModel> _rowsByName = new(StringComparer.Ordinal);

    private FightDetail _fight = FightDetail.Empty;
    private FightOptionViewModel _selectedFight;
    private DetailRowViewModel? _selectedRow;
    private bool _showHealSpells;
    private string _duration = "0:00";
    private string _totalDamage = "—";
    private string _totalHeal = "—";
    private string _groupDps = "—";
    private string _fightFame = "—";
    private string _sessionFame = "—";
    private string _famePerHour = "—";
    private string _selectedTitle = "Groupe";
    private bool _isEmpty = true;
    private bool _hasNoSpells = true;
    private bool _partyOnly;
    private string _partyInfo = "";
    private bool _partyMissing;
    private IReadOnlyList<double> _timeline = Array.Empty<double>();
    private IReadOnlyList<double> _healTimeline = Array.Empty<double>();

    public DetailViewModel(DamageMeter meter, SpellCatalog catalog)
    {
        _meter = meter;
        _catalog = catalog;
        _selectedFight = new FightOptionViewModel(null, "Combat en cours");
        Fights.Add(_selectedFight);
        ResetSessionFameCommand = new RelayCommand(() =>
        {
            _meter.ResetSessionFame();
            Refresh(DateTime.UtcNow);
        });
    }

    public ObservableCollection<FightOptionViewModel> Fights { get; } = new();
    public ObservableCollection<DetailRowViewModel> Rows { get; } = new();
    public ObservableCollection<SpellRowViewModel> Spells { get; } = new();
    public ICommand ResetSessionFameCommand { get; }

    public int SpellCount => _catalog.Count;

    /// <summary>Seulement le groupe (réglé par <see cref="MeterViewModel.PartyOnly"/>).</summary>
    public bool PartyOnly
    {
        get => _partyOnly;
        set { if (Set(ref _partyOnly, value)) Reshow(); }
    }

    /// <summary>« Groupe : 4 joueurs · 6 masqués » au-dessus du tableau.</summary>
    public string PartyInfo { get => _partyInfo; private set => Set(ref _partyInfo, value); }

    /// <summary>Filtre groupe actif, groupe pas encore signalé par le jeu, et des joueurs masqués.</summary>
    public bool PartyMissing { get => _partyMissing; private set => Set(ref _partyMissing, value); }

    public FightOptionViewModel SelectedFight
    {
        get => _selectedFight;
        set
        {
            if (value is null || !Set(ref _selectedFight, value)) return;
            Show(value.Fight ?? _meter.CurrentDetail());
        }
    }

    public DetailRowViewModel? SelectedRow
    {
        get => _selectedRow;
        set { if (Set(ref _selectedRow, value)) UpdateSelection(); }
    }

    public bool ShowDamageSpells
    {
        get => !_showHealSpells;
        set { if (value) SetHealSpells(false); }
    }

    public bool ShowHealSpells
    {
        get => _showHealSpells;
        set { if (value) SetHealSpells(true); }
    }

    public string Duration { get => _duration; private set => Set(ref _duration, value); }
    public string TotalDamage { get => _totalDamage; private set => Set(ref _totalDamage, value); }
    public string TotalHeal { get => _totalHeal; private set => Set(ref _totalHeal, value); }
    public string GroupDps { get => _groupDps; private set => Set(ref _groupDps, value); }
    public string FightFame { get => _fightFame; private set => Set(ref _fightFame, value); }
    public string SessionFame { get => _sessionFame; private set => Set(ref _sessionFame, value); }
    public string FamePerHour { get => _famePerHour; private set => Set(ref _famePerHour, value); }
    public string SelectedTitle { get => _selectedTitle; private set => Set(ref _selectedTitle, value); }
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }
    public bool HasNoSpells { get => _hasNoSpells; private set => Set(ref _hasNoSpells, value); }
    /// <summary>Dégâts par seconde lissés (5 s) du joueur sélectionné, ou du groupe.</summary>
    public IReadOnlyList<double> Timeline { get => _timeline; private set => Set(ref _timeline, value); }
    public IReadOnlyList<double> HealTimeline { get => _healTimeline; private set => Set(ref _healTimeline, value); }

    /// <summary>Appelé par le minuteur tant que la page principale est visible.</summary>
    public void Refresh(DateTime now)
    {
        SyncHistory();

        var fame = _meter.Fame(now);
        SessionFame = fame.Session > 0 ? MeterFormat.Compact(fame.Session) : "—";
        FamePerHour = fame.PerHour > 0 ? MeterFormat.Compact(fame.PerHour) + "/h" : "—";

        if (_selectedFight.IsCurrent) Show(_meter.CurrentDetail());
    }

    private void Reshow() => Show(_selectedFight.Fight ?? _meter.CurrentDetail());

    private void ToggleParty(DetailRowViewModel row)
    {
        if (row.IsLocal) return;
        if (row.IsInParty) _meter.RemovePartyMember(row.Name);
        else _meter.AddPartyMember(row.Name);
        Reshow();
    }

    /// <summary>Garde la liste de gauche alignée sur l'historique du meter, sans perdre la sélection.</summary>
    private void SyncHistory()
    {
        var history = _meter.History;
        var same = Fights.Count == history.Count + 1;
        for (var i = 0; same && i < history.Count; i++) same = Fights[i + 1].Fight?.Id == history[i].Id;
        if (same) return;

        var selectedId = _selectedFight.Fight?.Id;
        while (Fights.Count > 1) Fights.RemoveAt(Fights.Count - 1);
        foreach (var fight in history) Fights.Add(new FightOptionViewModel(fight, MeterFormat.FightLabel(fight)));

        var selected = Fights.FirstOrDefault(f => f.Fight?.Id == selectedId) ?? Fights[0];
        if (!ReferenceEquals(selected, _selectedFight)) SelectedFight = selected;
        else Raise(nameof(SelectedFight)); // la liste a été reconstruite : la ListBox doit resélectionner
    }

    private void Show(FightDetail all)
    {
        var fight = _partyOnly ? all.OnlyPlayers(_meter.IsInParty) : all;
        var hidden = all.Players.Count - fight.Players.Count;
        var members = _meter.PartyMembers.Count;
        PartyInfo = (_partyOnly ? $"Groupe : {members} joueur{(members > 1 ? "s" : "")}" : $"Tous : {all.Players.Count} joueurs")
            + (hidden > 0 ? $" · {hidden} masqué{(hidden > 1 ? "s" : "")}" : "");
        PartyMissing = _partyOnly && hidden > 0 && !_meter.PartyDetected;
        _fight = fight;
        var seconds = Math.Max(1.0, fight.Duration.TotalSeconds);

        Duration = MeterFormat.Duration(fight.Duration);
        TotalDamage = fight.TotalDamage > 0 ? MeterFormat.Compact(fight.TotalDamage) : "—";
        TotalHeal = fight.TotalHeal > 0 ? MeterFormat.Compact(fight.TotalHeal) : "—";
        GroupDps = fight.TotalDamage > 0 ? MeterFormat.Compact(fight.TotalDamage / seconds) + "/s" : "—";
        FightFame = fight.Fame > 0 ? MeterFormat.Compact(fight.Fame) : "—";
        IsEmpty = fight.Players.Count == 0;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < fight.Players.Count; i++)
        {
            var player = fight.Players[i];
            seen.Add(player.Name);
            if (!_rowsByName.TryGetValue(player.Name, out var row))
            {
                row = new DetailRowViewModel(player.Name, ToggleParty);
                row.Update(i + 1, player, _meter.IsInParty(player.Name));
                _rowsByName[player.Name] = row;
                Rows.Add(row);
            }
            else row.Update(i + 1, player, _meter.IsInParty(player.Name));
        }
        foreach (var gone in _rowsByName.Keys.Where(name => !seen.Contains(name)).ToList())
        {
            Rows.Remove(_rowsByName[gone]);
            _rowsByName.Remove(gone);
        }

        // Sélection : on garde le joueur choisi, sinon le joueur local, sinon le premier.
        if (_selectedRow is null || !_rowsByName.ContainsKey(_selectedRow.Name))
            SelectedRow = Rows.FirstOrDefault(r => r.IsLocal) ?? Rows.FirstOrDefault();
        else UpdateSelection();
    }

    private void SetHealSpells(bool heal)
    {
        _showHealSpells = heal;
        Raise(nameof(ShowDamageSpells));
        Raise(nameof(ShowHealSpells));
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var player = _selectedRow is null ? null : _fight.Players.FirstOrDefault(p => p.Name == _selectedRow.Name);
        SelectedTitle = player?.Name ?? "Groupe";

        // Courbe : joueur sélectionné, ou somme du groupe si personne.
        if (player is not null)
        {
            Timeline = MeterFormat.Smooth(player.DamagePerSecond);
            HealTimeline = MeterFormat.Smooth(player.HealPerSecond);
        }
        else
        {
            Timeline = MeterFormat.Smooth(Sum(_fight.Players.Select(p => p.DamagePerSecond)));
            HealTimeline = MeterFormat.Smooth(Sum(_fight.Players.Select(p => p.HealPerSecond)));
        }

        var heal = _showHealSpells;
        var spells = (player?.Spells ?? Array.Empty<SpellStats>())
            .Where(s => heal ? s.Heal > 0 : s.Damage > 0)
            .OrderByDescending(s => heal ? s.Heal : s.Damage)
            .ToList();
        var total = spells.Sum(s => heal ? s.Heal : s.Damage);
        var best = spells.Count > 0 ? (heal ? spells[0].Heal : spells[0].Damage) : 0;
        for (var i = 0; i < spells.Count; i++)
        {
            if (i >= Spells.Count) Spells.Add(new SpellRowViewModel());
            Spells[i].Update(spells[i], heal, total, best, _catalog);
        }
        while (Spells.Count > spells.Count) Spells.RemoveAt(Spells.Count - 1);
        HasNoSpells = spells.Count == 0;
    }

    private static double[] Sum(IEnumerable<IReadOnlyList<double>> series)
    {
        var list = series.ToList();
        var result = new double[list.Count == 0 ? 0 : list.Max(s => s.Count)];
        foreach (var s in list)
            for (var i = 0; i < s.Count; i++) result[i] += s[i];
        return result;
    }
}
