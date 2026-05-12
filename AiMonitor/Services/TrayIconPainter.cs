using System.Windows.Media;
using System.Windows.Media.Imaging;
using AiMonitor.Converters;
using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>
/// Builds tray icons whose colour matches the worst status currently
/// observed. Icons are 32×32 with a soft outline and a solid coloured disc
/// in the centre. Painted lazily and cached per <see cref="Status"/>.
/// </summary>
public sealed class TrayIconPainter
{
    private const int IconSize = 32;
    private readonly Dictionary<Status, ImageSource> _cache = new();

    public ImageSource For(Status worst)
    {
        if (_cache.TryGetValue(worst, out var cached)) return cached;

        var brush = StatusToBrushConverter.BrushFor(worst);
        var visual = new DrawingVisual();
        using (var ctx = visual.RenderOpen())
        {
            // White outer disc to ensure the icon stays visible on light AND
            // dark taskbars.
            ctx.DrawEllipse(Brushes.White, new Pen(brush, 2),
                new System.Windows.Point(IconSize / 2.0, IconSize / 2.0),
                IconSize / 2.0 - 1, IconSize / 2.0 - 1);
            // Coloured inner disc.
            ctx.DrawEllipse(brush, null,
                new System.Windows.Point(IconSize / 2.0, IconSize / 2.0),
                IconSize / 2.0 - 6, IconSize / 2.0 - 6);
        }

        var bitmap = new RenderTargetBitmap(IconSize, IconSize, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        _cache[worst] = bitmap;
        return bitmap;
    }

    /// <summary>
    /// Walks a snapshot summary in severity order and returns the worst
    /// status with a non-zero count. Used to pick the tray icon.
    /// </summary>
    public static Status WorstFrom(IReadOnlyDictionary<Status, int> summary)
    {
        if (summary.TryGetValue(Status.MajorOutage, out var n) && n > 0) return Status.MajorOutage;
        if (summary.TryGetValue(Status.PartialOutage, out n) && n > 0) return Status.PartialOutage;
        if (summary.TryGetValue(Status.Degraded, out n) && n > 0) return Status.Degraded;
        if (summary.TryGetValue(Status.Maintenance, out n) && n > 0) return Status.Maintenance;
        if (summary.TryGetValue(Status.Unknown, out n) && n > 0) return Status.Unknown;
        return Status.Operational;
    }
}
