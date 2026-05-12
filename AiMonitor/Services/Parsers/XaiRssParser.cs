using System.Globalization;
using System.Xml.Linq;
using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Parses the xAI-specific RSS feed at <c>status.x.ai/feed.xml</c>. xAI does
/// not use Atlassian Statuspage; each item carries a set of categories that
/// together encode lifecycle ("active"/"resolved") and severity
/// ("disruption" / "degraded" / "maintenance" / "available").
/// </summary>
public sealed class XaiRssParser : IProviderParser
{
    public ProviderStatus Parse(Provider provider, string payload)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Parse(payload);
        }
        catch (Exception ex)
        {
            return ProviderStatus.Unknown(provider, "invalid xai feed: " + ex.Message);
        }

        var now = DateTimeOffset.UtcNow;
        var fallback = new ProviderStatus
        {
            ProviderId = provider.Id,
            ProviderName = provider.Name,
            Status = Status.Operational,
            StatusLabel = Status.Operational.Label(),
            Description = "All Systems Operational",
            LastChecked = now,
            SourceUrl = provider.StatusUrl,
        };

        var channel = doc.Root?.Element("channel");
        if (channel is null) return fallback;

        Status bestStatus = (Status)(-1);
        string bestTitle = "";
        DateTimeOffset bestWhen = default;

        foreach (var item in channel.Elements("item"))
        {
            var title = (item.Element("title")?.Value ?? "").Trim();
            var pub = item.Element("pubDate")?.Value ?? "";
            var categories = item.Elements("category")
                .Select(c => c.Value.Trim().ToLowerInvariant())
                .ToArray();

            if (!categories.Contains("active")) continue;

            var status = ClassifyCategories(categories);
            TryParseRssDate(pub, out var when);

            if (Severity(status) > Severity(bestStatus) ||
                (status == bestStatus && when > bestWhen))
            {
                bestStatus = status;
                bestTitle = title;
                bestWhen = when;
            }
        }

        if (bestStatus == (Status)(-1)) return fallback;

        return new ProviderStatus
        {
            ProviderId = provider.Id,
            ProviderName = provider.Name,
            Status = bestStatus,
            StatusLabel = bestStatus.Label(),
            Description = bestTitle,
            IncidentTitle = bestTitle,
            MaintenanceTitle = bestStatus == Status.Maintenance ? bestTitle : "",
            ProviderUpdated = bestWhen == default ? null : bestWhen,
            LastChecked = now,
            SourceUrl = provider.StatusUrl,
        };
    }

    private static Status ClassifyCategories(string[] categories)
    {
        foreach (var c in categories)
        {
            switch (c)
            {
                case "maintenance": return Status.Maintenance;
                case "disruption": return Status.MajorOutage;
                case "degraded": return Status.Degraded;
            }
        }
        return Status.PartialOutage;
    }

    private static int Severity(Status s) => s switch
    {
        Status.MajorOutage => 4,
        Status.PartialOutage => 3,
        Status.Degraded => 2,
        Status.Maintenance => 1,
        _ => 0,
    };

    private static bool TryParseRssDate(string raw, out DateTimeOffset result)
    {
        raw = raw.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            result = default;
            return false;
        }
        return DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out result);
    }
}
