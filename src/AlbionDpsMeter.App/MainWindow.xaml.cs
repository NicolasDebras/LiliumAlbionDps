using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using AlbionDpsMeter.App.Services;
using AlbionDpsMeter.App.ViewModels;

namespace AlbionDpsMeter.App;

/// <summary>Page principale : tableau détaillé, sorts, courbe, historique et fame.</summary>
public partial class MainWindow : Window
{
    private const string MaximizeGlyph = "";
    private const string RestoreGlyph = "";

    private readonly AppSettings _settings;
    private readonly Thickness _frameMargin;

    public MainWindow(MeterViewModel viewModel, AppSettings settings)
    {
        InitializeComponent();
        DataContext = viewModel;
        _settings = settings;
        _frameMargin = Frame.Margin;

        // Jamais plus grande que l'écran (95 % de la zone de travail) : un petit écran garde une fenêtre entière.
        var area = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(settings.MainWidth, area.Width * 0.95));
        Height = Math.Max(MinHeight, Math.Min(settings.MainHeight, area.Height * 0.95));
        if (settings.MainLeft is { } left && settings.MainTop is { } top)
        {
            Left = left;
            Top = top;
            KeepOnScreen();
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (settings.MainMaximized) WindowState = WindowState.Maximized;

        StateChanged += (_, _) => ApplyState();
        ApplyState();
        SetupSorting(viewModel);
    }

    /// <summary>Appelé par l'appli au changement de mode et à la fermeture.</summary>
    public void SavePlacement()
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        // Jamais affichée (centrage pas encore calculé) : on garde les réglages tels quels.
        if (bounds.IsEmpty || double.IsNaN(bounds.Left) || double.IsNaN(bounds.Top)) return;
        _settings.MainLeft = bounds.Left;
        _settings.MainTop = bounds.Top;
        _settings.MainWidth = bounds.Width;
        _settings.MainHeight = bounds.Height;
        _settings.MainMaximized = WindowState == WindowState.Maximized;
    }

    /// <summary>Tri par dégâts au départ ; le tri suit les chiffres en direct (live sorting).</summary>
    private void SetupSorting(MeterViewModel viewModel)
    {
        var damage = PlayersGrid.Columns.First(c => c.SortMemberPath == nameof(DetailRowViewModel.Damage));
        damage.SortDirection = ListSortDirection.Descending;
        var view = CollectionViewSource.GetDefaultView(viewModel.Detail.Rows);
        view.SortDescriptions.Add(new SortDescription(damage.SortMemberPath, ListSortDirection.Descending));
        view.SortDescriptions.Add(new SortDescription(nameof(DetailRowViewModel.Name), ListSortDirection.Ascending));
        SyncLiveSorting(view);

        // Session PvP : même principe, tri par dégâts sur joueurs.
        var pvpDamage = PvpGrid.Columns.First(c => c.SortMemberPath == nameof(PvpRowViewModel.Damage));
        pvpDamage.SortDirection = ListSortDirection.Descending;
        var pvpView = CollectionViewSource.GetDefaultView(viewModel.Pvp.Rows);
        pvpView.SortDescriptions.Add(new SortDescription(nameof(PvpRowViewModel.Damage), ListSortDirection.Descending));
        pvpView.SortDescriptions.Add(new SortDescription(nameof(PvpRowViewModel.Name), ListSortDirection.Ascending));
        SyncLiveSorting(pvpView);
        PvpGrid.Sorting += (_, _) => Dispatcher.BeginInvoke(() => SyncLiveSorting(pvpView), DispatcherPriority.Background);
    }

    private void PlayersGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        // Le DataGrid applique son tri après l'événement : on recopie ensuite les colonnes triées.
        var view = CollectionViewSource.GetDefaultView(PlayersGrid.ItemsSource);
        Dispatcher.BeginInvoke(() => SyncLiveSorting(view), DispatcherPriority.Background);
    }

    private static void SyncLiveSorting(ICollectionView view)
    {
        if (view is not ICollectionViewLiveShaping live || !live.CanChangeLiveSorting) return;
        live.LiveSortingProperties.Clear();
        foreach (var sort in view.SortDescriptions) live.LiveSortingProperties.Add(sort.PropertyName);
        live.IsLiveSorting = true;
    }

    /// <summary>Fenêtre sans bordure : en plein écran, on se limite à la zone de travail (barre des tâches visible).</summary>
    private void ApplyState()
    {
        var maximized = WindowState == WindowState.Maximized;
        Frame.Margin = maximized ? new Thickness(0) : _frameMargin;
        MaxWidth = maximized ? SystemParameters.WorkArea.Width : double.PositiveInfinity;
        MaxHeight = maximized ? SystemParameters.WorkArea.Height : double.PositiveInfinity;
        MaximizeButton.Content = maximized ? RestoreGlyph : MaximizeGlyph;
        MaximizeButton.ToolTip = maximized ? "Restaurer" : "Agrandir";
    }

    private void KeepOnScreen()
    {
        var left = SystemParameters.VirtualScreenLeft;
        var top = SystemParameters.VirtualScreenTop;
        if (Left < left || Left > left + SystemParameters.VirtualScreenWidth - 120) Left = left + 80;
        if (Top < top || Top > top + SystemParameters.VirtualScreenHeight - 120) Top = top + 80;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed && WindowState == WindowState.Normal) DragMove();
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        var menu = MenuButton.ContextMenu!;
        menu.DataContext = DataContext;
        menu.PlacementTarget = MenuButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
}
