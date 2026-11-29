using System.Globalization;
using System.Windows.Data;

namespace AlbionDpsMeter.App.ViewModels;

/// <summary>true → false et inversement (ex. bouton désactivé pendant une mise à jour).</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
