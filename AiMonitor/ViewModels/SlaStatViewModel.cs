using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AiMonitor.ViewModels;

/// <summary>
/// One SLA stat-card displayed on a provider row (7-day, 30-day or 90-day).
/// Holds the headline percentage, an associated colour and a trend indicator
/// computed by comparing the current window against the same-length window
/// immediately before it.
/// </summary>
public sealed partial class SlaStatViewModel : ObservableObject
{
    /// <summary>Title shown above the percentage (e.g. "7-DAY UPTIME").</summary>
    [ObservableProperty] private string _title = "";

    /// <summary>Either a percentage (e.g. "99.95%") or "—" when unknown.</summary>
    [ObservableProperty] private string _value = "—";

    /// <summary>Brush applied to the percentage (green / amber / red).</summary>
    [ObservableProperty] private Brush _valueBrush = Brushes.Gray;

    /// <summary>
    /// True when we have enough data to render a meaningful percentage.
    /// </summary>
    [ObservableProperty] private bool _hasValue;

    /// <summary>Arrow rendered next to the delta (↑ ↓ → or empty).</summary>
    [ObservableProperty] private string _trendArrow = "";

    /// <summary>Formatted delta (e.g. "+0.02 pp" or "no trend data").</summary>
    [ObservableProperty] private string _trendText = "";

    /// <summary>Brush applied to the trend arrow + delta.</summary>
    [ObservableProperty] private Brush _trendBrush = Brushes.Gray;

    /// <summary>
    /// True when we have both a current and previous SLA value and can
    /// therefore show a real trend indicator (not just "no data").
    /// </summary>
    [ObservableProperty] private bool _hasTrend;
}
