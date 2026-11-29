using System.Windows.Input;
using System.Windows.Media;

namespace AlbionDpsMeter.App.ViewModels;

/// <summary>Entrée de légende du graphique superposé : clic pour masquer / réafficher la courbe du joueur.</summary>
public sealed class LegendItemViewModel : ObservableObject
{
    private bool _isVisible = true;
    private string _total = "";

    public LegendItemViewModel(string name, Brush brush, bool isLocal, Action<LegendItemViewModel> toggled)
    {
        Name = name;
        Brush = brush;
        IsLocal = isLocal;
        ToggleCommand = new RelayCommand(() =>
        {
            IsVisible = !IsVisible;
            toggled(this);
        });
    }

    public string Name { get; }
    public Brush Brush { get; }
    public bool IsLocal { get; }
    public ICommand ToggleCommand { get; }

    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }
    public string Total { get => _total; set => Set(ref _total, value); }
}
