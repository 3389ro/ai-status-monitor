using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using AiMonitor.Models;

namespace AiMonitor.Converters;

/// <summary>Converts a <see cref="Status"/> to its palette colour brush.</summary>
public sealed class StatusToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Operational = Freeze(Color.FromRgb(0x2E, 0xA0, 0x44));
    private static readonly SolidColorBrush Degraded = Freeze(Color.FromRgb(0xE6, 0xC0, 0x00));
    private static readonly SolidColorBrush Partial = Freeze(Color.FromRgb(0xE6, 0x7E, 0x22));
    private static readonly SolidColorBrush Major = Freeze(Color.FromRgb(0xC0, 0x39, 0x2B));
    private static readonly SolidColorBrush Maintenance = Freeze(Color.FromRgb(0x29, 0x80, 0xB9));
    private static readonly SolidColorBrush Unknown = Freeze(Color.FromRgb(0x95, 0xA5, 0xA6));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Status s ? BrushFor(s) : Unknown;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    public static SolidColorBrush BrushFor(Status s) => s switch
    {
        Status.Operational => Operational,
        Status.Degraded => Degraded,
        Status.PartialOutage => Partial,
        Status.MajorOutage => Major,
        Status.Maintenance => Maintenance,
        _ => Unknown,
    };

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
