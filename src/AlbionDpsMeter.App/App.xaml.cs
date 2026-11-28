using System.Windows;
using AlbionDpsMeter.App.Services;
using AlbionDpsMeter.App.ViewModels;

namespace AlbionDpsMeter.App;

public partial class App : Application
{
    private MeterViewModel? _viewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            AppPaths.LogError(args.Exception);
            args.Handled = true;
        };

        var settings = AppSettings.Load();
        _viewModel = new MeterViewModel(settings);
        var window = new MainWindow(_viewModel, settings);
        MainWindow = window;
        window.Show();
        _viewModel.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _viewModel?.Dispose();
        base.OnExit(e);
    }
}
