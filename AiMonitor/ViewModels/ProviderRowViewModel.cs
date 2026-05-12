using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AiMonitor.Models;
using AiMonitor.Services;

namespace AiMonitor.ViewModels;

/// <summary>One row in the dashboard provider list.</summary>
public sealed partial class ProviderRowViewModel : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _statusLabel = "";
    [ObservableProperty] private Status _status = Status.Unknown;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _incidentLine = "";
    [ObservableProperty] private string _maintenanceLine = "";
    [ObservableProperty] private string _providerUpdatedLine = "";
    [ObservableProperty] private string _checkedLine = "";
    [ObservableProperty] private string _sourceUrl = "";
    [ObservableProperty] private string _uptimeDetail = "";
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private string _expandLabel = "Show details ▾";

    /// <summary>SLA stat cards rendered next to the provider name.</summary>
    public SlaStatViewModel Sla7d { get; } = new() { Title = "7-DAY UPTIME" };
    public SlaStatViewModel Sla30d { get; } = new() { Title = "30-DAY UPTIME" };
    public SlaStatViewModel Sla90d { get; } = new() { Title = "90-DAY UPTIME" };

    /// <summary>Per-bucket statuses driving the sparkline visualisation.</summary>
    public ObservableCollection<Status> SparklineBuckets { get; } = new();

    /// <summary>Sub-component statuses (from provider's status page).</summary>
    public ObservableCollection<ComponentStatus> Components { get; } = new();

    [RelayCommand]
    private void ToggleExpand()
    {
        IsExpanded = !IsExpanded;
        ExpandLabel = IsExpanded
            ? LocalizationManager.Instance["row.hide_details"]
            : LocalizationManager.Instance["row.show_details"];
    }

    public void UpdateFrom(ProviderStatus s,
        double? uptime24h = null,
        double? uptime7d = null, double? prev7d = null,
        double? uptime30d = null, double? prev30d = null,
        double? uptime90d = null, double? prev90d = null,
        IReadOnlyList<Status>? sparkline = null)
    {
        var loc = LocalizationManager.Instance;
        // Re-seed the expand-label every refresh so it reflects the current
        // language (UI rows get re-built on language change).
        ExpandLabel = IsExpanded ? loc["row.hide_details"] : loc["row.show_details"];
        Name = s.ProviderName;
        Status = s.Status;
        StatusLabel = loc[s.Status.LocalizationKey()];
        Description = string.IsNullOrEmpty(s.Description) && s.Status == Models.Status.Operational
            ? loc["common.all_op_default"]
            : s.Description;
        IncidentLine = string.IsNullOrEmpty(s.IncidentTitle) || s.IncidentTitle == s.Description
            ? ""
            : $"{loc["common.incident"]}: {s.IncidentTitle}";
        MaintenanceLine = string.IsNullOrEmpty(s.MaintenanceTitle)
            ? ""
            : $"{loc["common.maintenance"]}: {s.MaintenanceTitle}";
        ProviderUpdatedLine = s.ProviderUpdated.HasValue
            ? $"{loc["common.provider_update"]}: " + s.ProviderUpdated.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : "";
        CheckedLine = $"{loc["common.checked"]}: " + s.LastChecked.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        SourceUrl = s.SourceUrl;

        // Three SLA stat-cards with trend arrows. Detail (in expander) still
        // surfaces the 24h % since it's too short for a trend comparison.
        PopulateStat(Sla7d, uptime7d, prev7d);
        PopulateStat(Sla30d, uptime30d, prev30d);
        PopulateStat(Sla90d, uptime90d, prev90d);

        UptimeDetail = $"24-hour SLA: {Format(uptime24h)}";

        if (sparkline is not null)
        {
            SparklineBuckets.Clear();
            foreach (var b in sparkline) SparklineBuckets.Add(b);
        }

        Components.Clear();
        foreach (var c in s.Components) Components.Add(c);
    }

    /// <summary>
    /// Renders an SLA value with the convention "—" for null. The dash is
    /// the universally-recognised "no data" glyph used by status dashboards.
    /// </summary>
    private static string Format(double? value) =>
        value.HasValue ? $"{value.Value:0.00}%" : "—";

    /// <summary>
    /// Treat any change inside this band (in percentage points) as "stable"
    /// rather than improving/degrading — avoids noisy ± arrows when the
    /// SLA wobbles around a clean number.
    /// </summary>
    private const double StableBandPp = 0.05;

    /// <summary>
    /// Populates one <see cref="SlaStatViewModel"/> with formatted value,
    /// colour and a trend indicator computed from the previous-period SLA.
    /// </summary>
    private static void PopulateStat(SlaStatViewModel stat, double? current, double? previous)
    {
        var loc = LocalizationManager.Instance;

        if (!current.HasValue)
        {
            stat.Value = "—";
            stat.ValueBrush = Brushes.Gray;
            stat.HasValue = false;
            stat.HasTrend = false;
            stat.TrendArrow = "";
            stat.TrendText = loc["row.insufficient"];
            stat.TrendBrush = Brushes.Gray;
            return;
        }

        stat.HasValue = true;
        stat.Value = $"{current.Value:0.00}%";
        stat.ValueBrush = BrushForUptime(current.Value);

        if (!previous.HasValue)
        {
            stat.HasTrend = false;
            stat.TrendArrow = "";
            stat.TrendText = loc["row.no_trend"];
            stat.TrendBrush = Brushes.Gray;
            return;
        }

        stat.HasTrend = true;
        var delta = current.Value - previous.Value;
        if (Math.Abs(delta) <= StableBandPp)
        {
            stat.TrendArrow = "→";
            stat.TrendText = loc["row.stable_vs_prev"];
            stat.TrendBrush = new SolidColorBrush(Color.FromRgb(0x8C, 0x97, 0xA4)); // muted
        }
        else if (delta > 0)
        {
            stat.TrendArrow = "↑";
            var label = loc["row.improved_vs_prev"];
            stat.TrendText = $"+{delta:0.00} {label}";
            stat.TrendBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x44)); // success
        }
        else
        {
            stat.TrendArrow = "↓";
            var label = loc["row.degraded_vs_prev"];
            stat.TrendText = $"{delta:0.00} {label}";
            stat.TrendBrush = new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B)); // danger
        }
        // Freeze the brushes so they can be cached/safely cross-threaded.
        if (stat.TrendBrush is SolidColorBrush sb1 && sb1.CanFreeze) sb1.Freeze();
        if (stat.ValueBrush is SolidColorBrush sb2 && sb2.CanFreeze) sb2.Freeze();
    }

    /// <summary>
    /// Maps an uptime % to the conventional traffic-light palette:
    /// 99.9+% green · 99.0–99.9% amber · &lt;99% red.
    /// </summary>
    private static Brush BrushForUptime(double value)
    {
        Color c;
        if (value >= 99.9) c = Color.FromRgb(0x2E, 0xA0, 0x44);
        else if (value >= 99.0) c = Color.FromRgb(0xE6, 0xC0, 0x00);
        else c = Color.FromRgb(0xC0, 0x39, 0x2B);
        var b = new SolidColorBrush(c);
        if (b.CanFreeze) b.Freeze();
        return b;
    }

    [RelayCommand]
    private void OpenPage()
    {
        if (string.IsNullOrEmpty(SourceUrl)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = SourceUrl,
                UseShellExecute = true,
            });
        }
        catch
        {
            // Best-effort: silently ignore browser launch failures.
        }
    }
}
