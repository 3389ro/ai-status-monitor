using System.Text.Json.Serialization;

namespace AiMonitor.Models;

/// <summary>
/// One incident reported by a provider, expressed as a half-open time
/// interval <c>[Start, End)</c>. A null <see cref="End"/> indicates an
/// ongoing incident — uptime computations treat it as still open at "now".
/// Intervals are deduplicated by (ProviderId, IncidentId).
/// </summary>
public sealed class IncidentInterval
{
    [JsonPropertyName("incident_id")]
    public string IncidentId { get; init; } = "";

    [JsonPropertyName("provider_id")]
    public string ProviderId { get; init; } = "";

    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    [JsonPropertyName("severity")]
    public string SeverityLabel { get; init; } = Status.Operational.Label();

    [JsonIgnore]
    public Status Severity
    {
        get => SeverityLabel switch
        {
            "Degraded" => Status.Degraded,
            "Partial Outage" => Status.PartialOutage,
            "Major Outage" => Status.MajorOutage,
            "Maintenance" => Status.Maintenance,
            "Operational" => Status.Operational,
            _ => Status.Unknown,
        };
        init => SeverityLabel = value.Label();
    }

    [JsonPropertyName("start")]
    public DateTimeOffset Start { get; init; }

    [JsonPropertyName("end")]
    public DateTimeOffset? End { get; set; }

    [JsonPropertyName("source")]
    public string Source { get; init; } = "import"; // "import" or "live"
}
