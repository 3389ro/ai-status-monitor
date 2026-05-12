using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AiMonitor.Converters;

/// <summary>
/// Returns <see cref="Visibility.Visible"/> when the bound string is
/// non-empty, otherwise <see cref="Visibility.Collapsed"/>. Used to hide
/// optional meta-data rows (incident, maintenance, provider update) when
/// the underlying value is missing.
/// </summary>
public sealed class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
