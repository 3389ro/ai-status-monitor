using System.Text.Json;
using System.Text.Json.Serialization;
using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Parses Atlassian Statuspage <c>summary.json</c> responses. The vast majority
/// of AI providers publish their status via Statuspage so this handles most
/// entries in the catalogue.
/// </summary>
public sealed class StatuspageParser : IProviderParser
{
    private const string IndicatorNone = "none";
    private const string IndicatorMinor = "minor";
    private const string IndicatorMajor = "major";
    private const string IndicatorCritical = "critical";
    private const string IndicatorMaintenance = "maintenance";

    private const string MaintInProgress = "in_progress";
    private const string MaintVerifying = "verifying";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public ProviderStatus Parse(Provider provider, string payload)
    {
        StatuspageSummary? summary;
        try
        {
            summary = JsonSerializer.Deserialize<StatuspageSummary>(payload, JsonOptions);
        }
        catch (JsonException ex)
        {
            return ProviderStatus.Unknown(provider, "invalid statuspage payload: " + ex.Message);
        }

        if (summary is null)
            return ProviderStatus.Unknown(provider, "empty statuspage payload");

        var status = MapIndicator(summary.Status?.Indicator);
        var description = summary.Status?.Description?.Trim() ?? "";
        var providerUpdated = summary.Page?.UpdatedAt;
        var incidentTitle = "";
        var maintenanceTitle = "";

        // Pick the freshest active incident.
        var latestIncident = summary.Incidents?
            .OrderByDescending(i => i.UpdatedAt)
            .FirstOrDefault();
        if (latestIncident is not null)
        {
            incidentTitle = (latestIncident.Name ?? "").Trim();
            if (latestIncident.UpdatedAt > providerUpdated)
                providerUpdated = latestIncident.UpdatedAt;
        }

        // If a maintenance window is currently in progress, surface its name
        // and force the Maintenance status when the indicator did not already
        // report it.
        if (summary.ScheduledMaintenances is not null)
        {
            foreach (var m in summary.ScheduledMaintenances)
            {
                var ms = (m.Status ?? "").Trim().ToLowerInvariant();
                if (ms is MaintInProgress or MaintVerifying)
                {
                    maintenanceTitle = (m.Name ?? "").Trim();
                    if (status == Status.Operational)
                        status = Status.Maintenance;
                    if (m.UpdatedAt > providerUpdated)
                        providerUpdated = m.UpdatedAt;
                }
            }
        }

        var components = ExtractComponents(summary.Components);

        return new ProviderStatus
        {
            ProviderId = provider.Id,
            ProviderName = provider.Name,
            Status = status,
            StatusLabel = status.Label(),
            Description = description,
            IncidentTitle = incidentTitle,
            MaintenanceTitle = maintenanceTitle,
            ProviderUpdated = providerUpdated,
            LastChecked = DateTimeOffset.UtcNow,
            SourceUrl = provider.StatusUrl,
            Components = components,
        };
    }

    /// <summary>
    /// Statuspage uses a per-component status vocabulary that differs from
    /// the top-level indicator strings; translate it once and skip "group"
    /// rows (parents that just aggregate child components).
    /// </summary>
    private static List<ComponentStatus> ExtractComponents(List<StatuspageComponent>? raw)
    {
        if (raw is null) return new List<ComponentStatus>();
        var result = new List<ComponentStatus>(raw.Count);
        foreach (var c in raw)
        {
            // Skip groups (they just aggregate their children).
            if (c.Group == true) continue;
            var status = MapComponentStatus(c.Status);
            result.Add(new ComponentStatus
            {
                Id = c.Id ?? "",
                Name = (c.Name ?? "").Trim(),
                Status = status,
                StatusLabel = status.Label(),
                UpdatedAt = c.UpdatedAt,
                Description = (c.Description ?? "").Trim(),
            });
        }
        return result;
    }

    private static Status MapComponentStatus(string? statusValue) =>
        (statusValue ?? "").Trim().ToLowerInvariant() switch
        {
            "operational" => Status.Operational,
            "degraded_performance" => Status.Degraded,
            "partial_outage" => Status.PartialOutage,
            "major_outage" => Status.MajorOutage,
            "under_maintenance" => Status.Maintenance,
            _ => Status.Unknown,
        };

    private static Status MapIndicator(string? indicator) =>
        (indicator ?? "").Trim().ToLowerInvariant() switch
        {
            IndicatorNone or "" => Status.Operational,
            IndicatorMinor => Status.Degraded,
            IndicatorMajor => Status.PartialOutage,
            IndicatorCritical => Status.MajorOutage,
            IndicatorMaintenance => Status.Maintenance,
            _ => Status.Unknown,
        };

    // --- DTOs --------------------------------------------------------------

    private sealed class StatuspageSummary
    {
        [JsonPropertyName("page")] public StatusPage? Page { get; set; }
        [JsonPropertyName("status")] public StatusBlock? Status { get; set; }
        [JsonPropertyName("components")] public List<StatuspageComponent>? Components { get; set; }
        [JsonPropertyName("incidents")] public List<Incident>? Incidents { get; set; }
        [JsonPropertyName("scheduled_maintenances")] public List<Maintenance>? ScheduledMaintenances { get; set; }
    }

    private sealed class StatuspageComponent
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("description")] public string? Description { get; set; }
        [JsonPropertyName("updated_at")] public DateTimeOffset? UpdatedAt { get; set; }
        [JsonPropertyName("group")] public bool? Group { get; set; }
    }

    private sealed class StatusPage
    {
        [JsonPropertyName("updated_at")] public DateTimeOffset? UpdatedAt { get; set; }
    }

    private sealed class StatusBlock
    {
        [JsonPropertyName("indicator")] public string? Indicator { get; set; }
        [JsonPropertyName("description")] public string? Description { get; set; }
    }

    private sealed class Incident
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
    }

    private sealed class Maintenance
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
    }
}
