using System.Windows;
using AiMonitor.Models;
using Hardcodet.Wpf.TaskbarNotification;

namespace AiMonitor.Services;

/// <summary>
/// Shows Windows balloon-tip / toast notifications via Hardcodet.NotifyIcon
/// when a provider transitions to a new status. On modern Windows the
/// balloon is rendered as a native Action Center toast automatically.
/// </summary>
public sealed class ToastNotifier
{
    private readonly ConfigStore _config;
    private TaskbarIcon? _tray;

    public ToastNotifier(ConfigStore config) => _config = config;

    /// <summary>Wires up the tray icon used as the notification source.</summary>
    public void AttachTo(TaskbarIcon tray) => _tray = tray;

    public void OnTransition(ProviderStatus previous, ProviderStatus next)
    {
        if (!_config.Get().ToastEnabled) return;
        if (_tray is null) return;

        var fromLabel = previous.Status.Label();
        var toLabel = next.Status.Label();
        var icon = SymbolFor(next.Status);
        var title = $"{next.ProviderName}: {toLabel}";
        var body = string.IsNullOrEmpty(next.IncidentTitle)
            ? $"Status changed from {fromLabel} to {toLabel}."
            : next.IncidentTitle;

        Application.Current?.Dispatcher.Invoke(() =>
        {
            try { _tray.ShowBalloonTip(title, body, icon); }
            catch { /* ignored: notifications are best effort */ }
        });
    }

    private static BalloonIcon SymbolFor(Status s) => s switch
    {
        Status.MajorOutage => BalloonIcon.Error,
        Status.PartialOutage => BalloonIcon.Warning,
        Status.Degraded => BalloonIcon.Warning,
        Status.Maintenance => BalloonIcon.Info,
        Status.Operational => BalloonIcon.Info,
        _ => BalloonIcon.None,
    };
}
