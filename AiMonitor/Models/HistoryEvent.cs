using System.Text.Json.Serialization;

namespace AiMonitor.Models;

/// <summary>Single status transition recorded in the local history log.</summary>
public sealed class HistoryEvent
{
    [JsonPropertyName("at")]
    public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;

    [JsonPropertyName("provider_id")]
    public string ProviderId { get; init; } = "";

    [JsonPropertyName("provider_name")]
    public string ProviderName { get; init; } = "";

    [JsonPropertyName("previous_status")]
    public string PreviousStatus { get; init; } = "";

    [JsonPropertyName("new_status")]
    public string NewStatus { get; init; } = "";

    [JsonPropertyName("incident_title")]
    public string IncidentTitle { get; init; } = "";

    [JsonPropertyName("maintenance_title")]
    public string MaintenanceTitle { get; init; } = "";

    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    [JsonPropertyName("source_url")]
    public string SourceUrl { get; init; } = "";
}
