using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AlbionDpsMeter.App.Services;
using AlbionDpsMeter.App.ViewModels;

namespace AlbionDpsMeter.App;

public partial class MainWindow : Window
{
    private const string PinGlyph = "";
    private const string PinnedGlyph = "";

    private readonly AppSettings _settings;

    public MainWindow(MeterViewModel viewModel, AppSettings settings)
    {
        InitializeComponent();
        DataContext = viewModel;
        _settings = settings;

        Left = settings.Left;
        Top = settings.Top;
        Width = settings.Width;
        Height = settings.Height;
        Opacity = Math.Clamp(settings.Opacity, 0.3, 1.0);
        Topmost = settings.Topmost;
        UpdatePinGlyph();
        KeepOnScreen();

        Closing += (_, _) =>
        {
            settings.Left = Left;
            settings.Top = Top;
            settings.Width = Width;
            settings.Height = Height;
            settings.Opacity = Opacity;
            settings.Topmost = Topmost;
        };
    }

    /// <summary>Si l'écran a changé depuis la dernière fois, ramène la fenêtre dans la zone visible.</summary>
    private void KeepOnScreen()
    {
        var left = SystemParameters.VirtualScreenLeft;
        var top = SystemParameters.VirtualScreenTop;
        if (Left < left || Left > left + SystemParameters.VirtualScreenWidth - 60) Left = left + 80;
        if (Top < top || Top > top + SystemParameters.VirtualScreenHeight - 60) Top = top + 120;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        UpdatePinGlyph();
    }

    private void UpdatePinGlyph() => PinButton.Content = Topmost ? PinnedGlyph : PinGlyph;

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        var menu = MenuButton.ContextMenu!;
        menu.DataContext = DataContext;
        menu.PlacementTarget = MenuButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Opacity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            Opacity = value;
            _settings.Opacity = value;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
