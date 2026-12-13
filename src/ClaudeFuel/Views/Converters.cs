using System.Globalization;
using System.Windows.Data;

namespace ClaudeFuel.Views;

/// <summary>Inverte um bool (ex.: IsEnabled = !IsRefreshing).</summary>
public sealed class Not : IValueConverter
{
    public static readonly Not Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
