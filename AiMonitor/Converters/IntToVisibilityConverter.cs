using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AiMonitor.Converters;

/// <summary>
/// Returns Visible when the bound integer is greater than zero. Used to hide
/// section headers (like "COMPONENTS") when the underlying collection is
/// empty.
/// </summary>
public sealed class IntToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var n = value switch
        {
            int i => i,
            long l => l,
            _ => 0,
        };
        return n > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
