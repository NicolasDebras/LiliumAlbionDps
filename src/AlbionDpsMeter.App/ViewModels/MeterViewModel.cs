using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AlbionDpsMeter.App.Services;
using AlbionDpsMeter.Capture;
using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.ViewModels;

public sealed class MeterViewModel : ObservableObject, IDisposable
{
    private readonly AppSettings _settings;
    private readonly DamageMeter _meter = new();
    private readonly DiagnosticLog _diagnostic = new();
    private readonly DispatcherTimer _timer;
    private AlbionCapture? _capture;
    private AlbionMessageRouter? _router;

    private string _duration = "0:00";
    private string _total = "—";
    private string _status = "Démarrage de la capture…";
    private bool _hasError;
    private bool _isEmpty = true;
    private string _fame = "";
    private int _tick;

    public MeterViewModel(AppSettings settings)
    {
        _settings = settings;
        _meter.AutoResetAfter = settings.AutoResetSeconds > 0 ? TimeSpan.FromSeconds(settings.AutoResetSeconds) : null;
        _diagnostic.Enabled = settings.Diagnostic;
        Detail = new DetailViewModel(_meter, LoadSpells());

        ResetCommand = new RelayCommand(() =>
        {
            _meter.Reset();
            Refresh();
        });
        CopyCommand = new RelayCommand(CopySummary);
        OpenFolderCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo(AppPaths.Folder) { UseShellExecute = true }));
        ShowCompactCommand = new RelayCommand(() => IsCompact = true);
        ShowMainCommand = new RelayCommand(() => IsCompact = false);

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Tick(), Dispatcher.CurrentDispatcher);
    }

    public ObservableCollection<PlayerRowViewModel> Rows { get; } = new();

    /// <summary>Page principale (tableau détaillé, sorts, courbe, historique, fame).</summary>
    public DetailViewModel Detail { get; }

    public ICommand ResetCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand ShowCompactCommand { get; }
    public ICommand ShowMainCommand { get; }

    /// <summary>Mode compact (overlay en jeu) ou page principale ; l'appli affiche la fenêtre correspondante.</summary>
    public bool IsCompact
    {
        get => _settings.CompactMode;
        set
        {
            if (_settings.CompactMode == value) return;
            _settings.CompactMode = value;
            Raise();
            Refresh();
        }
    }

    /// <summary>Fame de la session pour la barre de statut du mode compact (vide tant qu'aucune fame).</summary>
    public string Fame { get => _fame; private set => Set(ref _fame, value); }

    public string Duration { get => _duration; private set => Set(ref _duration, value); }
    public string Total { get => _total; private set => Set(ref _total, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool HasError { get => _hasError; private set => Set(ref _hasError, value); }
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }

    public bool ShowDamage
    {
        get => _settings.Sort == MeterSort.Damage;
        set { if (value) SetSort(MeterSort.Damage); }
    }

    public bool ShowHeal
    {
        get => _settings.Sort == MeterSort.Heal;
        set { if (value) SetSort(MeterSort.Heal); }
    }

    public bool OnlyMe
    {
        get => _settings.OnlyMe;
        set { _settings.OnlyMe = value; Raise(); Refresh(); }
    }

    public bool ResetOnZoneChange
    {
        get => _settings.ResetOnZoneChange;
        set { _settings.ResetOnZoneChange = value; Raise(); }
    }

    public bool AutoReset
    {
        get => _settings.AutoResetSeconds > 0;
        set
        {
            _settings.AutoResetSeconds = value ? 30 : 0;
            _meter.AutoResetAfter = value ? TimeSpan.FromSeconds(30) : null;
            Raise();
        }
    }

    public bool Diagnostic
    {
        get => _settings.Diagnostic;
        set
        {
            _settings.Diagnostic = value;
            try { _diagnostic.Enabled = value; }
            catch (Exception ex) { AppPaths.LogError(ex); }
            Raise();
        }
    }

    public void Start()
    {
        AlbionCodes codes;
        try
        {
            codes = AlbionCodes.LoadOrCreate(AppPaths.Codes);
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex);
            ShowError("albion-codes.json illisible : valeurs par défaut utilisées.");
            codes = new AlbionCodes();
        }

        _router = new AlbionMessageRouter(codes, _meter);
        _router.EventReceived += _diagnostic.Write;
        _router.ZoneJoined += _ =>
        {
            if (_settings.ResetOnZoneChange) _meter.Reset();
        };

        _capture = new AlbionCapture(_router);
        _capture.Error += AppPaths.LogError;

        Task.Run(() =>
        {
            try
            {
                _capture.Start();
                Dispatch(() => Status = $"En écoute sur {_capture.OpenedDeviceCount} interface(s) — changez de zone pour vous identifier");
            }
            catch (Exception ex)
            {
                AppPaths.LogError(ex);
                Dispatch(() => ShowError(ex.Message));
            }
        });

        Refresh();
        _timer.Start();
    }

    private void SetSort(MeterSort sort)
    {
        _settings.Sort = sort;
        Raise(nameof(ShowDamage));
        Raise(nameof(ShowHeal));
        Refresh();
    }

    /// <summary>Spells.json de l'utilisateur s'il existe (mise à jour sans recompiler), sinon celui embarqué.</summary>
    private static SpellCatalog LoadSpells()
    {
        var user = SpellCatalog.Load(AppPaths.Spells);
        if (user.Count > 0) return user;
        return SpellCatalog.Load(typeof(MeterViewModel).Assembly.GetManifestResourceStream("spells.json"));
    }

    /// <summary>250 ms : seule la vue visible est recalculée ; la page principale toutes les 500 ms.</summary>
    private void Tick()
    {
        _tick++;
        if (IsCompact || _tick % 2 == 0) Refresh();
    }

    private void Refresh()
    {
        var now = DateTime.UtcNow;
        var fame = _meter.Fame(now);
        Fame = fame.Session > 0 ? $"{MeterFormat.Compact(fame.Session)} fame · {MeterFormat.Compact(fame.PerHour)}/h" : "";

        if (!IsCompact) Detail.Refresh(now);
        else RefreshCompact();

        if (!HasError && _meter.LocalPlayerName is { } me && _capture is not null && _capture.OpenedDeviceCount > 0)
            Status = $"{me} · {_capture.OpenedDeviceCount} interface(s)" + (_settings.Diagnostic ? " · diagnostic" : "");
    }

    private void RefreshCompact()
    {
        var snapshot = _meter.Snapshot(_settings.Sort, _settings.OnlyMe);
        var heal = _settings.Sort == MeterSort.Heal;

        Duration = MeterFormat.Duration(snapshot.Duration);
        Total = snapshot.IsEmpty ? "—" : MeterFormat.Compact(heal ? snapshot.TotalHeal : snapshot.TotalDamage);
        IsEmpty = snapshot.IsEmpty;

        var best = snapshot.Players.Count > 0 ? (heal ? snapshot.Players[0].Heal : snapshot.Players[0].Damage) : 0;
        for (var i = 0; i < snapshot.Players.Count; i++)
        {
            if (i >= Rows.Count) Rows.Add(new PlayerRowViewModel());
            Rows[i].Update(i + 1, snapshot.Players[i], _settings.Sort, best);
        }
        while (Rows.Count > snapshot.Players.Count) Rows.RemoveAt(Rows.Count - 1);
    }

    private void CopySummary()
    {
        var snapshot = _meter.Snapshot(_settings.Sort, _settings.OnlyMe);
        if (snapshot.IsEmpty) return;
        try
        {
            Clipboard.SetText(MeterFormat.Summary(snapshot, _settings.Sort));
            Status = "Résumé copié — collez-le sur Discord";
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex); // presse-papiers occupé par une autre appli
        }
    }

    private void ShowError(string message)
    {
        HasError = true;
        Status = message;
    }

    private static void Dispatch(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);

    public void Dispose()
    {
        _timer.Stop();
        _capture?.Dispose();
        _diagnostic.Dispose();
        _settings.Save();
    }
}
