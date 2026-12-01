using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AlbionDpsMeter.App.Services;
using AlbionDpsMeter.Capture;
using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;
using AlbionDpsMeter.Core.Update;

namespace AlbionDpsMeter.App.ViewModels;

public sealed class MeterViewModel : ObservableObject, IDisposable
{
    private readonly AppSettings _settings;
    private readonly DamageMeter _meter = new();
    private readonly DiagnosticLog _diagnostic = new();
    private readonly DispatcherTimer _timer;
    private AlbionCapture? _capture;
    /// <summary>Relance de l'écoute différée (la carte réseau met quelques secondes à revenir après une veille).</summary>
    private DispatcherTimer? _restartTimer;
    private AlbionMessageRouter? _router;

    private string _duration = "0:00";
    private string _total = "—";
    private string _status = "Démarrage de la capture…";
    private bool _hasError;
    private bool _isEmpty = true;
    private string _fame = "";
    private int _tick;
    private DateTime _noticeUntil;

    private readonly Updater _updater = new();
    private readonly IconCache _icons = new();
    private ReleaseInfo? _release;
    private string _updateText = "";
    private bool _updateBusy;
    private bool _updateDismissed;
    private bool _needsZoneChange;

    public MeterViewModel(AppSettings settings)
    {
        _settings = settings;
        _meter.AutoResetAfter = settings.AutoResetSeconds > 0 ? TimeSpan.FromSeconds(settings.AutoResetSeconds) : null;
        _diagnostic.Enabled = settings.Diagnostic;
        _icons.Enabled = settings.ShowIcons;
        Detail = new DetailViewModel(_meter, LoadSpells(), _icons) { PartyOnly = settings.PartyOnly };
        Pvp = new PvpViewModel(_meter);

        ResetCommand = new RelayCommand(() =>
        {
            _meter.Reset();
            Refresh();
        });
        CopyCommand = new RelayCommand(CopySummary);
        OpenFolderCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo(AppPaths.Folder) { UseShellExecute = true }));
        ShowCompactCommand = new RelayCommand(() => IsCompact = true);
        ShowMainCommand = new RelayCommand(() => IsCompact = false);
        InstallUpdateCommand = new RelayCommand(() => _ = InstallUpdateAsync());
        OpenReleaseCommand = new RelayCommand(OpenRelease);
        CheckUpdateCommand = new RelayCommand(() => _ = CheckUpdateAsync(manual: true));
        ToggleIconsCommand = new RelayCommand(() => ShowIcons = !ShowIcons);
        DismissUpdateCommand = new RelayCommand(() =>
        {
            _updateDismissed = true;
            Raise(nameof(ShowUpdateBanner));
        });

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Tick(), Dispatcher.CurrentDispatcher);
    }

    public ObservableCollection<PlayerRowViewModel> Rows { get; } = new();

    /// <summary>Page principale (tableau détaillé, sorts, courbe, historique, fame).</summary>
    public DetailViewModel Detail { get; }

    /// <summary>Session PvP du groupe (vue « Session PvP » de la page principale).</summary>
    public PvpViewModel Pvp { get; }

    /// <summary>Page principale sur la session PvP plutôt que sur les combats (mémorisé).</summary>
    public bool ShowPvp
    {
        get => _settings.ShowPvp;
        set
        {
            if (_settings.ShowPvp == value) return;
            _settings.ShowPvp = value;
            Raise();
            Raise(nameof(ShowFights));
            Refresh();
        }
    }

    public bool ShowFights
    {
        get => !_settings.ShowPvp;
        set { if (value) ShowPvp = false; }
    }

    public ICommand ResetCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand ShowCompactCommand { get; }
    public ICommand ShowMainCommand { get; }
    public ICommand InstallUpdateCommand { get; }
    public ICommand OpenReleaseCommand { get; }
    public ICommand CheckUpdateCommand { get; }
    public ICommand DismissUpdateCommand { get; }
    public ICommand ToggleIconsCommand { get; }

    /// <summary>La mise à jour est installée : l'appli doit sauvegarder ses réglages et relancer l'exe.</summary>
    public event Action? RestartRequested;

    public string VersionText { get; } = $"v{Updater.Current.ToString(3)}";

    /// <summary>Une Release plus récente existe (bandeau de la page principale, bouton du mode compact).</summary>
    public bool UpdateAvailable => _release is not null;
    /// <summary>Faux en développement : le bouton ouvre alors la page de la Release.</summary>
    public bool CanInstallUpdate => Updater.CanSelfUpdate;
    public string UpdateText
    {
        get => _updateText;
        private set { if (Set(ref _updateText, value)) Raise(nameof(ShowUpdateBanner)); }
    }

    /// <summary>Bandeau de la page principale : mise à jour disponible ou résultat d'une recherche manuelle.</summary>
    public bool ShowUpdateBanner => !_updateDismissed && (UpdateAvailable || UpdateText.Length > 0);
    public bool UpdateBusy { get => _updateBusy; private set => Set(ref _updateBusy, value); }

    public bool CheckUpdatesAtStartup
    {
        get => _settings.CheckUpdates;
        set { _settings.CheckUpdates = value; Raise(); }
    }

    /// <summary>Icônes des sorts (render.albiononline.com, mises en cache) : activé par défaut.</summary>
    public bool ShowIcons
    {
        get => _settings.ShowIcons;
        set
        {
            if (_settings.ShowIcons == value) return;
            _settings.ShowIcons = value;
            _icons.Enabled = value;
            Raise();
            Detail.RefreshSpells();
        }
    }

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

    /// <summary>
    /// Combats vus sans joueur local identifié (meter lancé dans une zone déjà ouverte) : la page principale
    /// explique qu'un changement de zone suffit.
    /// </summary>
    public bool NeedsZoneChange { get => _needsZoneChange; private set => Set(ref _needsZoneChange, value); }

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

    /// <summary>Seulement les dégâts du groupe (et les siens) : compact et page principale.</summary>
    public bool PartyOnly
    {
        get => _settings.PartyOnly;
        set
        {
            if (_settings.PartyOnly == value) return;
            _settings.PartyOnly = value;
            Detail.PartyOnly = value;
            Raise();
            Raise(nameof(ShowEveryone));
            Refresh();
        }
    }

    /// <summary>Pendant de <see cref="PartyOnly"/> pour le sélecteur « Mon groupe / Tous ».</summary>
    public bool ShowEveryone
    {
        get => !PartyOnly;
        set { if (value) PartyOnly = false; }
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
        _router.RequestReceived += _diagnostic.WriteRequest;
        _router.ResponseReceived += _diagnostic.WriteResponse;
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
                Dispatch(() => Status = $"En écoute sur {_capture.OpenedDeviceCount} interface(s) — {IdentifyHint}");
            }
            catch (Exception ex)
            {
                AppPaths.LogError(ex);
                Dispatch(() => ShowError(ex.Message));
            }
        });

        // Après une veille ou un changement de réseau, les interfaces ouvertes ne reçoivent plus rien : on les rouvre.
        _restartTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _restartTimer.Tick += (_, _) => RestartCapture();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;

        Refresh();
        _timer.Start();

        Updater.CleanupPreviousUpdate();
        if (_settings.CheckUpdates) _ = CheckUpdateAsync(manual: false);
    }

    /// <summary>Recherche une Release plus récente ; silencieuse au démarrage (pas de réseau = pas de message).</summary>
    private async Task CheckUpdateAsync(bool manual)
    {
        if (UpdateBusy) return;
        UpdateBusy = true;
        if (manual)
        {
            _updateDismissed = false;
            UpdateText = "Recherche d'une mise à jour…";
        }
        try
        {
            _release = await _updater.CheckAsync();
            Raise(nameof(UpdateAvailable));
            Raise(nameof(ShowUpdateBanner));
            UpdateText = _release is { } r
                ? $"Version {r.Version.ToString(3)} disponible (vous avez {VersionText})"
                : manual ? $"Vous avez la dernière version ({VersionText})" : "";
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex);
            if (manual) UpdateText = "Impossible de joindre GitHub pour vérifier les mises à jour";
        }
        finally
        {
            UpdateBusy = false;
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (_release is not { } release || UpdateBusy) return;
        if (!Updater.CanSelfUpdate)
        {
            OpenRelease();
            return;
        }

        UpdateBusy = true;
        try
        {
            await _updater.InstallAsync(release, new Progress<string>(text => UpdateText = text));
            UpdateText = "Redémarrage…";
            RestartRequested?.Invoke();
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex);
            UpdateText = ex is UnauthorizedAccessException
                ? "Dossier protégé en écriture : téléchargez la mise à jour à la main (Voir la version)"
                : $"Échec de la mise à jour : {ex.Message}";
        }
        finally
        {
            UpdateBusy = false;
        }
    }

    private void OpenRelease()
    {
        var url = _release?.PageUrl is { Length: > 0 } page ? page : "https://github.com/NicolasDebras/LiliumAlbionDps/releases";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { AppPaths.LogError(ex); }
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

        if (!IsCompact)
        {
            Detail.Refresh(now);
            if (ShowPvp) Pvp.Refresh();
        }
        else RefreshCompact();

        NeedsZoneChange = _meter.NeedsZoneChange;
        if (_meter.LocalPlayerName is { } me && me != _settings.LastCharacter) _settings.LastCharacter = me;
        if (HasError || _capture is null || _capture.OpenedDeviceCount == 0) return;
        if (now < _noticeUntil) return; // message ponctuel (résumé copié, écoute relancée) : laissé quelques secondes
        if (_meter.LocalPlayerName is { } name)
            Status = $"{name} · {_capture.OpenedDeviceCount} interface(s)"
                + (_settings.Diagnostic ? $" · diagnostic · {_capture.DuplicateCount} renvoi(s) ignoré(s)" : "");
        else if (NeedsZoneChange)
            Status = $"Joueurs non identifiés — {IdentifyHint}";
    }

    /// <summary>Que faire quand le meter a été lancé dans une zone déjà ouverte.</summary>
    private string IdentifyHint =>
        (_settings.LastCharacter is { Length: > 0 } last ? $"{last} ? " : "")
        + "entrez ou sortez d'un bâtiment pour identifier les joueurs (pas besoin de déco/reco)";

    private void RefreshCompact()
    {
        var snapshot = _meter.Snapshot(_settings.Sort, _settings.OnlyMe, _settings.PartyOnly);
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
        string? text;
        if (!IsCompact && ShowPvp) text = Pvp.Summary();
        else
        {
            var snapshot = _meter.Snapshot(_settings.Sort, _settings.OnlyMe, _settings.PartyOnly);
            text = snapshot.IsEmpty ? null : MeterFormat.Summary(snapshot, _settings.Sort);
        }
        if (text is null) return;
        try
        {
            Clipboard.SetText(text);
            ShowNotice("Résumé copié — collez-le sur Discord");
        }
        catch (Exception ex)
        {
            AppPaths.LogError(ex); // presse-papiers occupé par une autre appli
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatch(ScheduleCaptureRestart);
    }

    private void OnNetworkChanged(object? sender, EventArgs e) => Dispatch(ScheduleCaptureRestart);

    /// <summary>Plusieurs signaux arrivent en rafale au réveil : une seule relance, 5 s après le dernier.</summary>
    private void ScheduleCaptureRestart()
    {
        if (_restartTimer is null) return;
        _restartTimer.Stop();
        _restartTimer.Start();
    }

    private void RestartCapture()
    {
        _restartTimer?.Stop();
        if (_capture is not { } capture) return;
        Task.Run(() =>
        {
            try
            {
                capture.Restart();
                Dispatch(() =>
                {
                    HasError = false;
                    ShowNotice($"Écoute relancée (réseau changé) sur {capture.OpenedDeviceCount} interface(s)");
                });
            }
            catch (Exception ex)
            {
                AppPaths.LogError(ex);
                Dispatch(() => ShowError(ex.Message));
            }
        });
    }

    /// <summary>Message ponctuel : sinon le statut habituel le remplace au rafraîchissement suivant (250 ms).</summary>
    private void ShowNotice(string message)
    {
        Status = message;
        _noticeUntil = DateTime.UtcNow.AddSeconds(4);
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
        _restartTimer?.Stop();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        _capture?.Dispose();
        _diagnostic.Dispose();
        _updater.Dispose();
        _icons.Dispose();
        _settings.Save();
    }
}
