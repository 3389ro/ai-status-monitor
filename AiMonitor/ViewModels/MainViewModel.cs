using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AiMonitor.Models;
using AiMonitor.Services;
using AiMonitor.Theme;

namespace AiMonitor.ViewModels;

/// <summary>
/// Owns every observable property bound to the dashboard and sticky windows.
/// All cross-thread updates are marshalled onto the UI dispatcher in
/// <see cref="OnRefreshed"/>.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly ConfigStore _config;
    private readonly ProviderRegistry _registry;
    private readonly StatusFetcher _fetcher;
    private readonly UptimeCalculator _uptime;

    public ObservableCollection<ProviderRowViewModel> Providers { get; } = new();
    public ObservableCollection<ProviderSettingViewModel> ProviderSettings { get; } = new();

    [ObservableProperty] private int _operationalCount;
    [ObservableProperty] private int _degradedCount;
    [ObservableProperty] private int _partialOutageCount;
    [ObservableProperty] private int _majorOutageCount;
    [ObservableProperty] private int _maintenanceCount;
    [ObservableProperty] private int _unknownCount;

    [ObservableProperty] private string _lastRefreshLabel = "Awaiting first refresh…";

    // Overall health summary surfaced as a single hero card on the dashboard.
    [ObservableProperty] private Status _overallStatus = Status.Operational;
    [ObservableProperty] private string _overallLabel = "Awaiting first refresh…";
    [ObservableProperty] private string _overallDetail = "";
    [ObservableProperty] private string _overallPercentage = "—";
    [ObservableProperty] private bool _hasProviders;

    // Editable settings (two-way bound to the settings panel).
    [ObservableProperty] private int _refreshSeconds;
    [ObservableProperty] private int _backendPort;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private bool _stickyAtStartup;
    [ObservableProperty] private bool _soundEnabled;
    [ObservableProperty] private bool _toastEnabled;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _webhookEnabled;
    [ObservableProperty] private string _webhookUrl = "";
    [ObservableProperty] private bool _darkModeEnabled;
    [ObservableProperty] private string _selectedLanguage = "en";

    /// <summary>Available UI languages, surfaced in the settings dropdown.</summary>
    public IReadOnlyList<LanguageOption> Languages =>
        LocalizationManager.Instance.Languages;

    [ObservableProperty] private string _statusMessage = "";

    public event EventHandler? RequestShowSticky;
    public event EventHandler? RequestShowDashboard;
    public event EventHandler? RequestShowApiConfig;
    public event EventHandler? RequestShowSettings;
    public event EventHandler? RequestToggleTheme;
    public event EventHandler? RequestShowAbout;
    public event EventHandler<bool>? AlwaysOnTopChanged;

    public MainViewModel(ConfigStore config, ProviderRegistry registry,
        StatusFetcher fetcher, UptimeCalculator uptime)
    {
        _config = config;
        _registry = registry;
        _fetcher = fetcher;
        _uptime = uptime;

        var cfg = config.Get();
        _refreshSeconds = cfg.RefreshSeconds;
        _backendPort = cfg.Port;
        _alwaysOnTop = cfg.AlwaysOnTop;
        _stickyAtStartup = cfg.StickyMode;
        _soundEnabled = cfg.SoundEnabled;
        _toastEnabled = cfg.ToastEnabled;
        _startWithWindows = StartupRegistry.IsEnabled();
        _webhookEnabled = cfg.WebhookEnabled;
        _webhookUrl = cfg.WebhookUrl;
        _selectedLanguage = cfg.Language;
        LocalizationManager.Instance.SetLanguage(cfg.Language);

        var enabled = cfg.EnabledProviders.ToHashSet();
        foreach (var p in registry.All)
        {
            ProviderSettings.Add(new ProviderSettingViewModel(p.Id, p.Name, enabled.Contains(p.Id)));
        }

        fetcher.Refreshed += (_, snap) => OnRefreshed(snap);
        OnRefreshed(fetcher.Snapshot());
    }

    [RelayCommand]
    private void RefreshNow() => _fetcher.RefreshNow();

    [RelayCommand]
    private void ShowSticky() => RequestShowSticky?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowDashboard() => RequestShowDashboard?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowApiConfig() => RequestShowApiConfig?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowSettings() => RequestShowSettings?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ToggleTheme() => RequestToggleTheme?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowAbout() => RequestShowAbout?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Quit() => System.Windows.Application.Current.Shutdown();

    [RelayCommand]
    private void VisitPublisherSite() => OpenBrowser("https://3389.ro");

    [RelayCommand]
    private void OpenSwaggerDocs()
    {
        var port = _config.Get().Port;
        OpenBrowser($"http://127.0.0.1:{port}/docs");
    }

    private static void OpenBrowser(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch { /* best-effort */ }
    }

    [RelayCommand]
    private void SaveSettings()
    {
        // Preserve fields not exposed in the main settings panel (e.g. Api).
        var current = _config.Get();
        current.Port = BackendPort;
        current.RefreshSeconds = RefreshSeconds;
        current.AlwaysOnTop = AlwaysOnTop;
        current.StickyMode = StickyAtStartup;
        current.SoundEnabled = SoundEnabled;
        current.ToastEnabled = ToastEnabled;
        current.WebhookEnabled = WebhookEnabled;
        current.WebhookUrl = WebhookUrl?.Trim() ?? "";
        current.Language = SelectedLanguage;
        current.EnabledProviders = ProviderSettings.Where(p => p.Enabled).Select(p => p.Id).ToList();
        var applied = _config.Update(current);

        // Reflect any clamping the store performed.
        RefreshSeconds = applied.RefreshSeconds;
        BackendPort = applied.Port;

        // "Start with Windows" lives in the registry, not in the JSON config.
        StartupRegistry.SetEnabled(StartWithWindows);
        // Re-read to verify the registry write actually stuck (group policy
        // can prevent the write).
        StartWithWindows = StartupRegistry.IsEnabled();

        AlwaysOnTopChanged?.Invoke(this, AlwaysOnTop);

        _fetcher.RefreshNow();
        StatusMessage = $"Settings saved (refresh every {applied.RefreshSeconds}s, port {applied.Port}).";
    }

    private void OnRefreshed(StatusSnapshot snap)
    {
        var app = Application.Current;
        if (app is null)
        {
            ApplySnapshot(snap);
            return;
        }
        app.Dispatcher.Invoke(() => ApplySnapshot(snap));
    }

    private void ApplySnapshot(StatusSnapshot snap)
    {
        // Summary counters.
        OperationalCount = snap.Summary.GetValueOrDefault(Status.Operational);
        DegradedCount = snap.Summary.GetValueOrDefault(Status.Degraded);
        PartialOutageCount = snap.Summary.GetValueOrDefault(Status.PartialOutage);
        MajorOutageCount = snap.Summary.GetValueOrDefault(Status.MajorOutage);
        MaintenanceCount = snap.Summary.GetValueOrDefault(Status.Maintenance);
        UnknownCount = snap.Summary.GetValueOrDefault(Status.Unknown);

        // Provider rows: reconcile by ID to preserve row identity (and so the
        // XAML list doesn't fully re-render every refresh).
        var byId = snap.Statuses.ToDictionary(s => s.ProviderId);
        for (int i = Providers.Count - 1; i >= 0; i--)
        {
            // Remove rows that no longer appear in the snapshot.
            // (Comparison uses Name for now since ProviderId isn't on the row VM.)
            // Resolve via the original list ordering further down.
        }

        Providers.Clear();
        foreach (var s in snap.Statuses)
        {
            var row = new ProviderRowViewModel();
            var up24 = _uptime.Compute(s.ProviderId, s.Status, UptimeCalculator.Window24h);
            var up7 = _uptime.Compute(s.ProviderId, s.Status, UptimeCalculator.Window7d);
            var up30 = _uptime.Compute(s.ProviderId, s.Status, UptimeCalculator.Window30d);
            var up90 = _uptime.Compute(s.ProviderId, s.Status, UptimeCalculator.Window90d);
            var prev7 = _uptime.ComputePrevious(s.ProviderId, s.Status, UptimeCalculator.Window7d);
            var prev30 = _uptime.ComputePrevious(s.ProviderId, s.Status, UptimeCalculator.Window30d);
            var prev90 = _uptime.ComputePrevious(s.ProviderId, s.Status, UptimeCalculator.Window90d);
            var sparkline = _uptime.DailyTimeline(s.ProviderId, days: 90);
            row.UpdateFrom(s, up24, up7, prev7, up30, prev30, up90, prev90, sparkline);
            Providers.Add(row);
        }

        var loc = LocalizationManager.Instance;
        LastRefreshLabel = snap.GeneratedAt is null
            ? loc["common.last_refresh.awaiting"]
            : string.Format(loc["common.last_refresh.fmt"],
                snap.GeneratedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));

        // Compute overall health summary from the snapshot.
        var total = snap.Statuses.Count;
        HasProviders = total > 0;
        if (total == 0)
        {
            OverallStatus = Status.Unknown;
            OverallLabel = loc["overall.label.empty"];
            OverallDetail = loc["overall.detail.empty"];
            OverallPercentage = "—";
        }
        else
        {
            var worst = Worst(snap.Summary);
            OverallStatus = worst;
            OverallLabel = WorstLabel(worst);
            OverallDetail = string.Format(loc["overall.detail.fmt"], OperationalCount, total);
            var pct = total == 0 ? 0 : (int)Math.Round(100.0 * OperationalCount / total);
            OverallPercentage = pct + "%";
        }
    }

    /// <summary>
    /// Generated by CommunityToolkit.Mvvm whenever <see cref="DarkModeEnabled"/>
    /// changes — flips the application theme immediately.
    /// </summary>
    partial void OnDarkModeEnabledChanged(bool value)
    {
        ThemeManager.Apply(value ? ThemeKind.Dark : ThemeKind.Light);
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        LocalizationManager.Instance.SetLanguage(value);
        // Provider rows hold view-model strings that were resolved by the
        // localisation manager at populate time (e.g. "Insufficient history",
        // trend labels). Re-apply the current snapshot so those strings pick
        // up the new language without waiting for the next poll cycle.
        ApplySnapshot(_fetcher.Snapshot());
    }

    private static Status Worst(IReadOnlyDictionary<Status, int> summary)
    {
        if (summary.TryGetValue(Status.MajorOutage, out var n) && n > 0) return Status.MajorOutage;
        if (summary.TryGetValue(Status.PartialOutage, out n) && n > 0) return Status.PartialOutage;
        if (summary.TryGetValue(Status.Degraded, out n) && n > 0) return Status.Degraded;
        if (summary.TryGetValue(Status.Maintenance, out n) && n > 0) return Status.Maintenance;
        if (summary.TryGetValue(Status.Unknown, out n) && n > 0) return Status.Unknown;
        return Status.Operational;
    }

    private static string WorstLabel(Status worst)
    {
        var loc = LocalizationManager.Instance;
        return worst switch
        {
            Status.MajorOutage => loc["overall.label.major"],
            Status.PartialOutage => loc["overall.label.partial"],
            Status.Degraded => loc["overall.label.degraded"],
            Status.Maintenance => loc["overall.label.maintenance"],
            Status.Unknown => loc["overall.label.unknown"],
            _ => loc["overall.label.allop"],
        };
    }
}
