using System.Globalization;
using System.Xml.Linq;
using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Parses the public Azure status RSS feed and applies a coarse keyword
/// heuristic to classify incidents. Azure does not expose a machine-readable
/// severity, so this is the most reliable available signal.
/// </summary>
public sealed class AzureParser : IProviderParser
{
    private const int RecentHours = 12;

    public ProviderStatus Parse(Provider provider, string payload)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Parse(payload);
        }
        catch (Exception ex)
        {
            return ProviderStatus.Unknown(provider, "invalid azure feed: " + ex.Message);
        }

        var now = DateTimeOffset.UtcNow;
        var threshold = now.AddHours(-RecentHours);
        var tag = (provider.ServiceTag ?? "").Trim().ToLowerInvariant();

        var defaultResult = new ProviderStatus
        {
            ProviderId = provider.Id,
            ProviderName = provider.Name,
            Status = Status.Operational,
            StatusLabel = Status.Operational.Label(),
            Description = "No recent incidents reported",
            LastChecked = now,
            SourceUrl = provider.StatusUrl,
        };

        var channel = doc.Root?.Element("channel");
        if (channel is null) return defaultResult;

        foreach (var item in channel.Elements("item"))
        {
            var title = (item.Element("title")?.Value ?? "").Trim();
            var desc = item.Element("description")?.Value ?? "";
            var pubDateRaw = item.Element("pubDate")?.Value ?? "";
            var categories = item.Elements("category").Select(c => c.Value).ToArray();

            if (!TryParseRssDate(pubDateRaw, out var pub) || pub < threshold)
                continue;

            if (!string.IsNullOrEmpty(tag) && !Matches(title, desc, categories, tag))
                continue;

            var status = Classify(title, desc);
            return new ProviderStatus
            {
                ProviderId = provider.Id,
                ProviderName = provider.Name,
                Status = status,
                StatusLabel = status.Label(),
                Description = title,
                IncidentTitle = title,
                ProviderUpdated = pub,
                LastChecked = now,
                SourceUrl = provider.StatusUrl,
            };
        }

        return defaultResult;
    }

    private static bool Matches(string title, string description, string[] categories, string tagLower)
    {
        if (title.ToLowerInvariant().Contains(tagLower)) return true;
        if (description.ToLowerInvariant().Contains(tagLower)) return true;
        foreach (var c in categories)
            if (c.ToLowerInvariant().Contains(tagLower)) return true;
        return false;
    }

    private static Status Classify(string title, string description)
    {
        var s = (title + " " + description).ToLowerInvariant();
        if (s.Contains("maintenance")) return Status.Maintenance;
        if (s.Contains("outage") || s.Contains("unavailable")) return Status.MajorOutage;
        if (s.Contains("degraded") || s.Contains("performance")) return Status.Degraded;
        if (s.Contains("issue") || s.Contains("impact")) return Status.PartialOutage;
        return Status.Operational;
    }

    private static bool TryParseRssDate(string raw, out DateTimeOffset result)
    {
        raw = raw.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            result = default;
            return false;
        }
        string[] formats =
        {
            "ddd, dd MMM yyyy HH:mm:ss zzz",
            "ddd, dd MMM yyyy HH:mm:ss 'GMT'",
            "dd MMM yyyy HH:mm:ss zzz",
            "dd MMM yyyy HH:mm:ss 'GMT'",
        };
        if (DateTimeOffset.TryParseExact(raw, formats,
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out result))
            return true;
        return DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out result);
    }
}
