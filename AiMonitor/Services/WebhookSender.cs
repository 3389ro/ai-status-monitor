using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>
/// Posts a JSON payload to the user-configured webhook URL whenever a
/// provider transitions to a new status. The payload uses a generic shape
/// that works as-is with Slack/Discord/Teams/Zapier "incoming webhook"
/// receivers (they ignore the unknown fields and key off the <c>text</c>
/// property, which is included for compatibility).
/// </summary>
public sealed class WebhookSender : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly ConfigStore _config;
    private readonly HttpClient _http;

    public WebhookSender(ConfigStore config)
    {
        _config = config;
        _http = new HttpClient { Timeout = Timeout };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AIStatusMonitor-Webhook/1.0");
    }

    public async Task OnTransitionAsync(ProviderStatus previous, ProviderStatus next)
    {
        var cfg = _config.Get();
        if (!cfg.WebhookEnabled || string.IsNullOrWhiteSpace(cfg.WebhookUrl)) return;
        if (!Uri.TryCreate(cfg.WebhookUrl, UriKind.Absolute, out var uri)) return;

        var fromLabel = previous.Status.Label();
        var toLabel = next.Status.Label();
        var summary = string.IsNullOrEmpty(next.IncidentTitle) ? next.Description : next.IncidentTitle;
        var line = $"{next.ProviderName}: {fromLabel} → {toLabel}" +
                   (string.IsNullOrEmpty(summary) ? "" : $" — {summary}");

        var payload = new
        {
            // Slack/Discord/Teams pick up "text".
            text = line,
            // Structured form for receivers that prefer JSON fields.
            provider_id = next.ProviderId,
            provider_name = next.ProviderName,
            previous_status = fromLabel,
            new_status = toLabel,
            severity = SeverityFor(next),
            description = next.Description,
            incident_title = next.IncidentTitle,
            maintenance_title = next.MaintenanceTitle,
            source_url = next.SourceUrl,
            timestamp = DateTimeOffset.UtcNow,
        };

        try
        {
            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var resp = await _http.PostAsync(uri, content).ConfigureAwait(false);
            // Don't surface non-2xx responses; webhooks are best-effort.
            _ = resp.StatusCode;
        }
        catch
        {
            // Network errors must never crash the fetcher loop.
        }
    }

    private static string SeverityFor(ProviderStatus s) => s.Status switch
    {
        Status.MajorOutage => "critical",
        Status.PartialOutage => "high",
        Status.Degraded => "medium",
        Status.Maintenance => "info",
        Status.Operational => "ok",
        _ => "info",
    };

    public void Dispose() => _http.Dispose();
}
