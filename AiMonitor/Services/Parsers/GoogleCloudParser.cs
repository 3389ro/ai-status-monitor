using System.Text.Json;
using System.Text.Json.Serialization;
using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Parses the Google Cloud Status <c>incidents.json</c> feed. The same feed
/// powers Vertex AI, Gemini API and AI Studio reporting; provider entries
/// supply a <see cref="Provider.ServiceTag"/> used to filter incidents.
/// </summary>
public sealed class GoogleCloudParser : IProviderParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public ProviderStatus Parse(Provider provider, string payload)
    {
        List<GoogleIncident>? incidents;
        try
        {
            incidents = JsonSerializer.Deserialize<List<GoogleIncident>>(payload, JsonOptions);
        }
        catch (JsonException ex)
        {
            return ProviderStatus.Unknown(provider, "invalid google cloud payload: " + ex.Message);
        }

        if (incidents is null || incidents.Count == 0)
            return Operational(provider);

        var tag = (provider.ServiceTag ?? "").Trim().ToLowerInvariant();

        // Most recent unresolved incident affecting this product.
        var match = incidents
            .Where(i => !i.End.HasValue)
            .Where(i => Affects(i, tag))
            .OrderByDescending(i => i.Modified)
            .FirstOrDefault();

        if (match is null) return Operational(provider);

        var status = MapSeverity(match.Severity);
        var title = (match.ExternalDesc ?? "").Trim();
        var updated = match.MostRecentUpdate?.When ?? match.Modified;

        return new ProviderStatus
        {
            ProviderId = provider.Id,
            ProviderName = provider.Name,
            Status = status,
            StatusLabel = status.Label(),
            Description = title,
            IncidentTitle = title,
            ProviderUpdated = updated,
            LastChecked = DateTimeOffset.UtcNow,
            SourceUrl = provider.StatusUrl,
        };
    }

    private static ProviderStatus Operational(Provider provider) => new()
    {
        ProviderId = provider.Id,
        ProviderName = provider.Name,
        Status = Status.Operational,
        StatusLabel = Status.Operational.Label(),
        Description = "All Systems Operational",
        LastChecked = DateTimeOffset.UtcNow,
        SourceUrl = provider.StatusUrl,
    };

    private static bool Affects(GoogleIncident incident, string tagLower)
    {
        if (string.IsNullOrEmpty(tagLower)) return true;
        return incident.AffectedProducts?.Any(p =>
            (p.Title ?? "").ToLowerInvariant().Contains(tagLower)) ?? false;
    }

    private static Status MapSeverity(string? severity) =>
        (severity ?? "").Trim().ToLowerInvariant() switch
        {
            "high" => Status.MajorOutage,
            "medium" => Status.PartialOutage,
            "low" => Status.Degraded,
            _ => Status.Degraded,
        };

    // --- DTOs --------------------------------------------------------------

    private sealed class GoogleIncident
    {
        [JsonPropertyName("begin")] public DateTimeOffset? Begin { get; set; }
        [JsonPropertyName("end")] public DateTimeOffset? End { get; set; }
        [JsonPropertyName("modified")] public DateTimeOffset Modified { get; set; }
        [JsonPropertyName("external_desc")] public string? ExternalDesc { get; set; }
        [JsonPropertyName("severity")] public string? Severity { get; set; }
        [JsonPropertyName("affected_products")] public List<AffectedProduct>? AffectedProducts { get; set; }
        [JsonPropertyName("most_recent_update")] public Update? MostRecentUpdate { get; set; }
    }

    private sealed class AffectedProduct
    {
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("id")] public string? Id { get; set; }
    }

    private sealed class Update
    {
        [JsonPropertyName("when")] public DateTimeOffset When { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
    }
}
