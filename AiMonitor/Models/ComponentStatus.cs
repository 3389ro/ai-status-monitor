using System.Text.Json.Serialization;

namespace AiMonitor.Models;

/// <summary>
/// One sub-component reported on a provider's status page (e.g. "claude.ai",
/// "console.anthropic.com", "Claude Code"). The overall provider status is
/// the worst of all components.
/// </summary>
public sealed class ComponentStatus
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = "";

    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("status")]
    public string StatusLabel { get; init; } = Status.Operational.Label();

    [JsonIgnore]
    public Status Status { get; init; } = Status.Operational;

    [JsonPropertyName("updated_at")]
    public DateTimeOffset? UpdatedAt { get; init; }

    [JsonPropertyName("description")]
    public string Description { get; init; } = "";
}
