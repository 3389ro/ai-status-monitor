using System.Text.Json;
using System.Text.Json.Serialization;
using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Parses an Instatus status-page <c>summary.json</c> response. Instatus is the
/// platform Perplexity moved to after leaving Atlassian Statuspage. The summary
/// endpoint reports the overall page state plus any currently-active incidents
/// and maintenances. Instatus does not expose a public incident-history JSON
/// endpoint (<c>/v2/incidents.json</c>, <c>/history.json</c> and the RSS/Atom
/// feeds all 404), so historical SLA for Instatus providers is built from live
/// observation only — <see cref="HistoryImporter"/> imports nothing for them.
/// </summary>
public sealed class InstatusParser : IProviderParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public ProviderStatus Parse(Provider provider, string payload)
    {
        InstatusSummary? summary;
        try
        {
            summary = JsonSerializer.Deserialize<InstatusSummary>(payload, JsonOptions);
        }
        catch (JsonException ex)
        {
            return ProviderStatus.Unknown(provider, "invalid instatus payload: " + ex.Message);
        }

        if (summary?.Page is null)
            return ProviderStatus.Unknown(provider, "empty instatus payload");

        var incidents = summary.ActiveIncidents ?? new List<InstatusIncident>();
        var maintenances = summary.ActiveMaintenances ?? new List<InstatusIncident>();

        var latestIncident = incidents
            .OrderByDescending(i => i.UpdatedAt ?? i.InsertedAt)
            .FirstOrDefault();
        var latestMaintenance = maintenances
            .OrderByDescending(m => m.UpdatedAt ?? m.InsertedAt)
            .FirstOrDefault();

        var status = MapPageStatus(summary.Page.Status, incidents, maintenances.Count > 0);

        var description = status == Status.Operational
            ? "All Systems Operational"
            : latestIncident?.Name?.Trim()
              ?? latestMaintenance?.Name?.Trim()
              ?? "Service disruption reported";

        DateTimeOffset? updated = null;
        foreach (var t in new[]
                 {
                     latestIncident?.UpdatedAt, latestIncident?.InsertedAt,
                     latestMaintenance?.UpdatedAt, latestMaintenance?.InsertedAt,
                 })
        {
            if (t is not null && (updated is null || t > updated)) updated = t;
        }

        return new ProviderStatus
        {
            ProviderId = provider.Id,
            ProviderName = provider.Name,
            Status = status,
            StatusLabel = status.Label(),
            Description = description,
            IncidentTitle = latestIncident?.Name?.Trim() ?? "",
            MaintenanceTitle = latestMaintenance?.Name?.Trim() ?? "",
            ProviderUpdated = updated,
            LastChecked = DateTimeOffset.UtcNow,
            SourceUrl = provider.StatusUrl,
        };
    }

    /// <summary>
    /// Maps the Instatus page-level status string. That string is only a
    /// coarse UP / HASISSUES / UNDERMAINTENANCE tri-state, so when the page
    /// is flagged as having issues the severity is refined from the worst
    /// active incident's impact.
    /// </summary>
    private static Status MapPageStatus(string? pageStatus,
        List<InstatusIncident> incidents, bool hasMaintenance)
    {
        switch ((pageStatus ?? "").Trim().ToUpperInvariant())
        {
            case "UP":
            case "ALLOPERATIONAL":
            case "OPERATIONAL":
                return Status.Operational;
            case "UNDERMAINTENANCE":
                return Status.Maintenance;
            case "HASISSUES":
                var worst = Status.Degraded;
                foreach (var i in incidents)
                {
                    var s = MapImpact(i.Impact);
                    if (Severity(s) > Severity(worst)) worst = s;
                }
                return worst;
            case "":
                return Status.Unknown;
            default:
                return hasMaintenance ? Status.Maintenance : Status.Degraded;
        }
    }

    private static Status MapImpact(string? impact) =>
        (impact ?? "").Trim().ToUpperInvariant() switch
        {
            "MINOR" => Status.Degraded,
            "MAJOR" => Status.PartialOutage,
            "CRITICAL" => Status.MajorOutage,
            "MAINTENANCE" => Status.Maintenance,
            _ => Status.Degraded,
        };

    private static int Severity(Status s) => s switch
    {
        Status.MajorOutage => 5,
        Status.PartialOutage => 4,
        Status.Degraded => 3,
        Status.Maintenance => 2,
        Status.Unknown => 1,
        _ => 0,
    };

    // --- DTOs --------------------------------------------------------------

    private sealed class InstatusSummary
    {
        [JsonPropertyName("page")] public InstatusPage? Page { get; set; }
        [JsonPropertyName("activeIncidents")] public List<InstatusIncident>? ActiveIncidents { get; set; }
        [JsonPropertyName("activeMaintenances")] public List<InstatusIncident>? ActiveMaintenances { get; set; }
    }

    private sealed class InstatusPage
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("url")] public string? Url { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
    }

    private sealed class InstatusIncident
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("impact")] public string? Impact { get; set; }
        [JsonPropertyName("insertedAt")] public DateTimeOffset? InsertedAt { get; set; }
        [JsonPropertyName("updatedAt")] public DateTimeOffset? UpdatedAt { get; set; }
    }
}
