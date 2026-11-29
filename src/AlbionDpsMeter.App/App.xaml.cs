using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using AlbionDpsMeter.App.Services;
using AlbionDpsMeter.App.ViewModels;

namespace AlbionDpsMeter.App;

/// <summary>
/// Deux fenêtres pour une seule capture : la page principale et le mode compact (overlay en jeu).
/// Une seule est visible ; fermer l'une ou l'autre quitte l'appli.
/// </summary>
public partial class App : Application
{
    private MeterViewModel? _viewModel;
    private AppSettings? _settings;
    private MainWindow? _main;
    private CompactWindow? _compact;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            AppPaths.LogError(args.Exception);
            args.Handled = true;
        };

        _settings = AppSettings.Load();
        _viewModel = new MeterViewModel(_settings);
        _main = new MainWindow(_viewModel, _settings);
        _compact = new CompactWindow(_viewModel, _settings);
        // Fermeture par la barre des tâches (Alt+F4…) : on quitte aussi.
        _main.Closed += (_, _) => Shutdown();
        _compact.Closed += (_, _) => Shutdown();

        _viewModel.PropertyChanged += OnViewModelChanged;
        _viewModel.RestartRequested += Restart;
        ShowMode();
        _viewModel.Start();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MeterViewModel.IsCompact)) ShowMode();
    }

    private void ShowMode()
    {
        if (_viewModel is null || _main is null || _compact is null) return;
        Window show = _viewModel.IsCompact ? _compact : _main;
        Window hide = _viewModel.IsCompact ? _main : _compact;

        if (hide.IsVisible)
        {
            SavePlacements();
            hide.Hide();
        }
        MainWindow = show;
        show.Show();
        if (show.WindowState == WindowState.Minimized) show.WindowState = WindowState.Normal;
        show.Activate();
    }

    /// <summary>Après une mise à jour : réglages sauvegardés d'abord, pour que la nouvelle version les retrouve.</summary>
    private void Restart()
    {
        SavePlacements();
        _settings?.Save();
        if (Environment.ProcessPath is { } exe)
        {
            try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); }
            catch (Exception ex) { AppPaths.LogError(ex); }
        }
        Shutdown();
    }

    private void SavePlacements()
    {
        _main?.SavePlacement();
        _compact?.SavePlacement();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SavePlacements();
        _viewModel?.Dispose();
        base.OnExit(e);
    }
}
