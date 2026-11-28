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

    public MeterViewModel(AppSettings settings)
    {
        _settings = settings;
        _meter.AutoResetAfter = settings.AutoResetSeconds > 0 ? TimeSpan.FromSeconds(settings.AutoResetSeconds) : null;
        _diagnostic.Enabled = settings.Diagnostic;

        ResetCommand = new RelayCommand(_meter.Reset);
        CopyCommand = new RelayCommand(CopySummary);
        OpenFolderCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo(AppPaths.Folder) { UseShellExecute = true }));

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
    }

    public ObservableCollection<PlayerRowViewModel> Rows { get; } = new();

    public ICommand ResetCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand OpenFolderCommand { get; }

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

        _timer.Start();
    }

    private void SetSort(MeterSort sort)
    {
        _settings.Sort = sort;
        Raise(nameof(ShowDamage));
        Raise(nameof(ShowHeal));
        Refresh();
    }

    private void Refresh()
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

        if (!HasError && _meter.LocalPlayerName is { } me && _capture is not null && _capture.OpenedDeviceCount > 0)
            Status = $"{me} · {_capture.OpenedDeviceCount} interface(s)" + (_settings.Diagnostic ? " · diagnostic" : "");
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
