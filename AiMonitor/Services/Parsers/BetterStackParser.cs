using System.Text.Json;
using System.Text.Json.Serialization;
using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Parses a Better Stack (formerly Better Uptime) status-page <c>index.json</c>
/// document. Better Stack is the platform Hugging Face moved to after leaving
/// Atlassian Statuspage. A single <c>index.json</c> carries both the live state
/// (<c>data.attributes.aggregate_state</c> plus a per-resource status list) and
/// ~90 days of daily uptime history embedded in each resource's
/// <c>status_history</c> array — so the same endpoint feeds both this live
/// parser and <see cref="HistoryImporter"/>. The DTOs are exposed as public
/// nested types so the importer can reuse them.
/// </summary>
public sealed class BetterStackParser : IProviderParser
{
    private const string ResourceType = "status_page_resource";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static BetterStackDocument? Deserialize(string payload) =>
        JsonSerializer.Deserialize<BetterStackDocument>(payload, JsonOptions);

    public ProviderStatus Parse(Provider provider, string payload)
    {
        BetterStackDocument? doc;
        try
        {
            doc = Deserialize(payload);
        }
        catch (JsonException ex)
        {
            return ProviderStatus.Unknown(provider, "invalid better stack payload: " + ex.Message);
        }

        if (doc?.Data?.Attributes is null)
            return ProviderStatus.Unknown(provider, "empty better stack payload");

        var status = MapState(doc.Data.Attributes.AggregateState);

        var components = new List<ComponentStatus>();
        var affected = new List<string>();
        foreach (var item in doc.Included ?? new List<BetterStackIncluded>())
        {
            if (!string.Equals(item.Type, ResourceType, StringComparison.OrdinalIgnoreCase))
                continue;
            var a = item.Attributes;
            if (a is null) continue;

            var name = ResourceName(a);
            var compStatus = MapState(a.Status);
            components.Add(new ComponentStatus
            {
                Id = item.Id ?? "",
                Name = name,
                Status = compStatus,
                StatusLabel = compStatus.Label(),
                Description = (a.Explanation ?? "").Trim(),
            });
            if (compStatus.IsNonOperational()) affected.Add(name);
        }

        var affectedSummary = string.Join(", ", affected);
        var description = status == Status.Operational
            ? "All Systems Operational"
            : affected.Count > 0 ? affectedSummary : "Service disruption reported";

        return new ProviderStatus
        {
            ProviderId = provider.Id,
            ProviderName = provider.Name,
            Status = status,
            StatusLabel = status.Label(),
            Description = description,
            IncidentTitle = status.IsNonOperational() ? affectedSummary : "",
            ProviderUpdated = doc.Data.Attributes.UpdatedAt,
            LastChecked = DateTimeOffset.UtcNow,
            SourceUrl = provider.StatusUrl,
            Components = components,
        };
    }

    public static string ResourceName(BetterStackResourceAttributes a) =>
        (!string.IsNullOrWhiteSpace(a.ExplicitName) ? a.ExplicitName! : a.PublicName ?? "").Trim();

    /// <summary>
    /// Maps a Better Stack state string (<c>operational</c>, <c>degraded</c>,
    /// <c>downtime</c>, <c>maintenance</c>) to the canonical status.
    /// </summary>
    public static Status MapState(string? state) =>
        (state ?? "").Trim().ToLowerInvariant() switch
        {
            "operational" => Status.Operational,
            "degraded" => Status.Degraded,
            "downtime" => Status.MajorOutage,
            "maintenance" or "under_maintenance" => Status.Maintenance,
            _ => Status.Unknown,
        };

    // --- DTOs (public so HistoryImporter can reuse them) -------------------

    public sealed class BetterStackDocument
    {
        [JsonPropertyName("data")] public BetterStackData? Data { get; set; }
        [JsonPropertyName("included")] public List<BetterStackIncluded>? Included { get; set; }
    }

    public sealed class BetterStackData
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("type")] public string? Type { get; set; }
        [JsonPropertyName("attributes")] public BetterStackPageAttributes? Attributes { get; set; }
    }

    public sealed class BetterStackPageAttributes
    {
        [JsonPropertyName("aggregate_state")] public string? AggregateState { get; set; }
        [JsonPropertyName("updated_at")] public DateTimeOffset? UpdatedAt { get; set; }
    }

    public sealed class BetterStackIncluded
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("type")] public string? Type { get; set; }
        [JsonPropertyName("attributes")] public BetterStackResourceAttributes? Attributes { get; set; }
    }

    public sealed class BetterStackResourceAttributes
    {
        [JsonPropertyName("public_name")] public string? PublicName { get; set; }
        [JsonPropertyName("explicit_name")] public string? ExplicitName { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("explanation")] public string? Explanation { get; set; }
        [JsonPropertyName("status_history")] public List<BetterStackHistoryDay>? StatusHistory { get; set; }
    }

    public sealed class BetterStackHistoryDay
    {
        [JsonPropertyName("day")] public string? Day { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("downtime_duration")] public double DowntimeDuration { get; set; }
        [JsonPropertyName("maintenance_duration")] public double MaintenanceDuration { get; set; }
    }
}
