using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ProjectAtlas.App.Converters;

public sealed class WidthWeightToStarGridLengthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var weight = value is double number && number > 0 ? number : 0.1;
        return new GridLength(weight, GridUnitType.Star);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
