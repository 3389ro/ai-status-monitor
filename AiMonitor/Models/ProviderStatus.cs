using System.Text.Json.Serialization;

namespace AiMonitor.Models;

/// <summary>
/// Normalised result returned by every parser. The shape is exposed by the
/// HTTP API and stored in history snapshots.
/// </summary>
public sealed class ProviderStatus
{
    [JsonPropertyName("provider_id")]
    public string ProviderId { get; init; } = "";

    [JsonPropertyName("provider_name")]
    public string ProviderName { get; init; } = "";

    [JsonPropertyName("status")]
    public string StatusLabel { get; init; } = Status.Unknown.Label();

    [JsonIgnore]
    public Status Status { get; init; } = Status.Unknown;

    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    [JsonPropertyName("incident_title")]
    public string IncidentTitle { get; init; } = "";

    [JsonPropertyName("maintenance_title")]
    public string MaintenanceTitle { get; init; } = "";

    [JsonPropertyName("provider_updated_at")]
    public DateTimeOffset? ProviderUpdated { get; init; }

    [JsonPropertyName("last_checked_at")]
    public DateTimeOffset LastChecked { get; init; } = DateTimeOffset.UtcNow;

    [JsonPropertyName("source_url")]
    public string SourceUrl { get; init; } = "";

    [JsonPropertyName("fetch_error")]
    public string FetchError { get; init; } = "";

    /// <summary>
    /// Sub-component statuses sourced directly from the provider's status
    /// page (empty when the provider doesn't publish components, e.g. Azure
    /// or xAI). Surfaced to the UI as an expandable per-component list.
    /// </summary>
    [JsonPropertyName("components")]
    public List<ComponentStatus> Components { get; init; } = new();

    /// <summary>
    /// Convenience factory for the Unknown sentinel status used as a graceful
    /// fallback when a fetch or parse step fails.
    /// </summary>
    public static ProviderStatus Unknown(Provider provider, string reason) => new()
    {
        ProviderId = provider.Id,
        ProviderName = provider.Name,
        Status = Models.Status.Unknown,
        StatusLabel = Models.Status.Unknown.Label(),
        Description = reason,
        SourceUrl = provider.StatusUrl,
        FetchError = reason,
        LastChecked = DateTimeOffset.UtcNow,
    };
}
