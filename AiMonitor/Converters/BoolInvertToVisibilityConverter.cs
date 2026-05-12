using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AiMonitor.Converters;

/// <summary>
/// Returns <see cref="Visibility.Visible"/> when the bound boolean is
/// <c>false</c>, otherwise <see cref="Visibility.Collapsed"/>. Used to drive
/// empty-state placeholders without an extra negate step in XAML.
/// </summary>
public sealed class BoolInvertToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var truthy = value is bool b && b;
        return truthy ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
