using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ChocoMochaLauncher.Controls;

public sealed class ProgressBarFillWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, global::System.Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4
            || values.Any(value => value == DependencyProperty.UnsetValue)
            || values.Any(value => value is not double))
        {
            return 0d;
        }

        var width = (double)values[0];
        var minimum = (double)values[1];
        var maximum = (double)values[2];
        var value = (double)values[3];
        if (!double.IsFinite(width) || maximum <= minimum)
        {
            return 0d;
        }

        var ratio = Math.Clamp((value - minimum) / (maximum - minimum), 0d, 1d);
        return Math.Max(0d, width * ratio);
    }

    public object[] ConvertBack(object value, global::System.Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
