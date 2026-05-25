using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AiMonitor.Models;
using AiMonitor.Services.Parsers;

namespace AiMonitor.Services;

/// <summary>
/// At startup, fetches each provider's public incident archive and back-fills
/// the local <see cref="IncidentLog"/> with one interval per incident (so the
/// SLA reflects real history, not just observations since first launch).
/// Supports all four parser types: Statuspage, Google Cloud, Azure RSS and
/// xAI RSS. Already-imported providers are skipped on subsequent runs but
/// re-importing is safe — IncidentLog deduplicates by (provider, incident_id).
/// </summary>
public sealed class HistoryImporter : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private const string UserAgent = "AIStatusMonitor-HistoryImporter/1.0";

    private readonly ConfigStore _config;
    private readonly ProviderRegistry _registry;
    private readonly IncidentLog _incidents;
    private readonly HttpClient _http;

    public HistoryImporter(ConfigStore config, ProviderRegistry registry, IncidentLog incidents)
    {
        _config = config;
        _registry = registry;
        _incidents = incidents;
        _http = new HttpClient { Timeout = Timeout };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/xml");
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/xml");
    }

    /// <summary>
    /// Force-imports every provider regardless of the imported-providers
    /// flag. Useful after a data-model migration; called automatically when
    /// the legacy flag is detected with the old history layout.
    /// </summary>
    public async Task ImportAllAsync(CancellationToken token = default)
    {
        var imported = new HashSet<string>();
        foreach (var provider in _registry.All)
        {
            try
            {
                var added = await ImportProviderAsync(provider, token).ConfigureAwait(false);
                if (added > 0) imported.Add(provider.Id);
            }
            catch { /* per-provider best-effort */ }
        }
        var cfg = _config.Get();
        cfg.ImportedHistoryProviders = imported.ToList();
        _config.Update(cfg);
    }

    /// <summary>
    /// Imports providers that have not yet been recorded as imported in the
    /// configuration. Only marks a provider as imported when at least one
    /// interval was actually retrieved — providers that returned zero
    /// intervals (transient TLS issue, fetch error, etc.) will be retried
    /// on the next launch instead of staying permanently flagged as done.
    /// </summary>
    public async Task ImportPendingAsync(CancellationToken token = default)
    {
        var cfg = _config.Get();
        var imported = new HashSet<string>(cfg.ImportedHistoryProviders);

        // Index the IncidentLog once so we can decide whether a provider
        // is *truly* imported (has intervals on disk) or only "flagged"
        // (in config but with 0 intervals — likely because the user wiped
        // incidents.json or an earlier import failed silently).
        var counts = new Dictionary<string, int>();
        foreach (var i in _incidents.All())
        {
            counts[i.ProviderId] = counts.GetValueOrDefault(i.ProviderId) + 1;
        }

        foreach (var provider in _registry.All)
        {
            var hasData = counts.GetValueOrDefault(provider.Id) > 0;
            if (imported.Contains(provider.Id) && hasData) continue;

            try
            {
                var added = await ImportProviderAsync(provider, token).ConfigureAwait(false);
                if (added > 0) imported.Add(provider.Id);
                else imported.Remove(provider.Id); // allow retry next launch
            }
            catch
            {
                imported.Remove(provider.Id);
            }
        }

        var updated = _config.Get();
        updated.ImportedHistoryProviders = imported.ToList();
        _config.Update(updated);
    }

    /// <summary>
    /// Dispatches the import to the parser-specific implementation. Returns
    /// the number of intervals actually written to the IncidentLog so the
    /// caller can decide whether to retry on a future launch.
    /// </summary>
    private Task<int> ImportProviderAsync(Provider provider, CancellationToken token) =>
        provider.Parser switch
        {
            ParserKind.Statuspage => ImportStatuspageAsync(provider, token),
            ParserKind.GoogleCloud => ImportGoogleCloudAsync(provider, token),
            ParserKind.Azure => ImportAzureAsync(provider, token),
            ParserKind.XaiRss => ImportXaiAsync(provider, token),
            ParserKind.BetterStack => ImportBetterStackAsync(provider, token),
            // Instatus exposes no public incident-history endpoint and
            // Unsupported providers have no endpoint at all — both build SLA
            // from live observation only.
            _ => Task.FromResult(0),
        };

    // --- Statuspage --------------------------------------------------------

    private async Task<int> ImportStatuspageAsync(Provider provider, CancellationToken token)
    {
        var baseUrl = StatuspageBase(provider.FetchUrl);
        var json = await _http.GetStringAsync(baseUrl + "/api/v2/incidents.json", token).ConfigureAwait(false);
        var doc = JsonSerializer.Deserialize<StatuspageIncidentsResponse>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        var intervals = new List<IncidentInterval>();
        foreach (var inc in doc?.Incidents ?? new List<StatuspageIncidentEntry>())
        {
            if (inc.CreatedAt is null) continue;
            var severity = MapStatuspageImpact(inc.Impact);
            if (severity == Status.Operational) continue;
            intervals.Add(new IncidentInterval
            {
                IncidentId = "sp-" + (inc.Id ?? Guid.NewGuid().ToString("N")),
                ProviderId = provider.Id,
                Title = inc.Name ?? "",
                Severity = severity,
                Start = inc.CreatedAt.Value,
                End = inc.ResolvedAt,
                Source = "import",
            });
        }

        // Some Statuspage providers keep an empty incident archive but still
        // publish the per-day "uptime showcase" bars on the status page itself
        // (MiniMax, SiliconFlow). When `incidents.json` gave us nothing, fall
        // back to scraping those bars so the SLA is not stuck on "Insufficient
        // history" for a provider that does have a usable history.
        if (intervals.Count == 0)
        {
            try
            {
                intervals.AddRange(
                    await ImportUptimeShowcaseAsync(provider, baseUrl, token).ConfigureAwait(false));
            }
            catch { /* best-effort — the page HTML or history.json may be unavailable */ }
        }

        if (intervals.Count > 0) _incidents.Upsert(intervals);
        return intervals.Count;
    }

    private static string StatuspageBase(string fetchUrl)
    {
        var u = new Uri(fetchUrl);
        return $"{u.Scheme}://{u.Host}";
    }

    // --- Statuspage uptime showcase ----------------------------------------

    private static readonly Regex UptimeRectRegex = new(
        "<rect\\b[^>]*?\\bfill=\"#([0-9A-Fa-f]{6})\"[^>]*?\\bclass=\"uptime-day component-([A-Za-z0-9]+) day-(\\d+)\"",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Parses the per-day "uptime showcase" SVG bars rendered on a Statuspage
    /// status page. Each <c>&lt;rect class="uptime-day component-X day-N"&gt;</c>
    /// is one calendar day; its <c>fill</c> colour encodes that day's uptime on
    /// a green→yellow→red gradient (the page's configured green = a perfect
    /// day, the no-data grey = not yet monitored). The bars carry no duration,
    /// so each non-perfect day becomes a nominal one-hour interval — the same
    /// approximation the Better Stack importer makes. Day colours are split by
    /// which gradient half they fall in: the red half (a genuine outage day)
    /// becomes a Partial Outage that counts toward the SLA; the green-yellow
    /// half (a 99-point-something day) becomes Degraded, which shows on the
    /// timeline but is excluded from the headline SLA, matching invariant #3.
    /// An Operational coverage marker is recorded at the earliest monitored
    /// day so the SLA window is anchored.
    /// </summary>
    private async Task<List<IncidentInterval>> ImportUptimeShowcaseAsync(
        Provider provider, string baseUrl, CancellationToken token)
    {
        var result = new List<IncidentInterval>();

        // The bar colours are themeable per page — read the exact operational,
        // outage and no-data hex values from history.json rather than guessing.
        var historyJson = await _http.GetStringAsync(baseUrl + "/history.json", token).ConfigureAwait(false);
        var pageCfg = JsonSerializer.Deserialize<StatuspageHistory>(historyJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })?.PageStatus?.Page;
        var green = (pageCfg?.CssGreens ?? "").Trim().TrimStart('#');
        var red = (pageCfg?.CssReds ?? "").Trim().TrimStart('#');
        var noData = string.IsNullOrWhiteSpace(pageCfg?.CssNoData)
            ? "C1C5CB" : pageCfg!.CssNoData!.Trim().TrimStart('#');
        if (string.IsNullOrEmpty(green) || string.IsNullOrEmpty(red))
            return result; // can't classify days without both gradient endpoints

        var html = await _http.GetStringAsync(baseUrl + "/", token).ConfigureAwait(false);
        var rects = UptimeRectRegex.Matches(html);
        if (rects.Count == 0) return result;

        var maxDay = 0;
        foreach (Match m in rects)
            maxDay = Math.Max(maxDay, int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));

        var today = DateTimeOffset.UtcNow.UtcDateTime.Date;
        DateTimeOffset? earliestCovered = null;

        foreach (Match m in rects)
        {
            var fill = m.Groups[1].Value;
            var componentId = m.Groups[2].Value;
            var dayIndex = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);

            // No-data days are not coverage — skip them entirely.
            if (fill.Equals(noData, StringComparison.OrdinalIgnoreCase)) continue;

            // day-N is a relative index (day-maxDay == today), so resolve it to
            // an absolute UTC date — that keeps the IncidentId stable across
            // re-imports even though the index shifts each day.
            var dayStart = new DateTimeOffset(today.AddDays(-(maxDay - dayIndex)), TimeSpan.Zero);
            if (earliestCovered is null || dayStart < earliestCovered) earliestCovered = dayStart;

            // A perfect (pure-green) day — counts as coverage, not an incident.
            if (fill.Equals(green, StringComparison.OrdinalIgnoreCase)) continue;

            // Off-green day. Classify by which gradient half the colour sits in:
            // closer to the outage red → a real outage day; otherwise it was a
            // 99-point-something day, tracked as Degraded only.
            var severity = HexDistanceSquared(fill, red) < HexDistanceSquared(fill, green)
                ? Status.PartialOutage
                : Status.Degraded;

            result.Add(new IncidentInterval
            {
                IncidentId = $"sp-uptime-{provider.Id}-{componentId}-{dayStart:yyyy-MM-dd}",
                ProviderId = provider.Id,
                Title = $"Reduced uptime ({dayStart:yyyy-MM-dd})",
                Severity = severity,
                Start = dayStart,
                End = dayStart.AddHours(1),
                Source = "import",
            });
        }

        if (earliestCovered is not null)
        {
            result.Add(new IncidentInterval
            {
                IncidentId = $"sp-uptime-{provider.Id}-coverage",
                ProviderId = provider.Id,
                Title = "(history coverage start)",
                Severity = Status.Operational,
                Start = earliestCovered.Value,
                End = earliestCovered.Value.AddDays(1),
                Source = "import",
            });
        }

        return result;
    }

    /// <summary>
    /// Squared RGB distance between two 6-digit hex colours (no leading '#').
    /// Returns <see cref="int.MaxValue"/> for unparseable input so it never
    /// wins a "closest colour" comparison.
    /// </summary>
    private static int HexDistanceSquared(string a, string b)
    {
        if (!TryParseHex(a, out var ar, out var ag, out var ab) ||
            !TryParseHex(b, out var br, out var bg, out var bb))
            return int.MaxValue;
        int dr = ar - br, dg = ag - bg, db = ab - bb;
        return dr * dr + dg * dg + db * db;
    }

    private static bool TryParseHex(string hex, out int r, out int g, out int b)
    {
        r = g = b = 0;
        if (string.IsNullOrEmpty(hex) || hex.Length != 6) return false;
        return int.TryParse(hex.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
            && int.TryParse(hex.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
            && int.TryParse(hex.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    private static Status MapStatuspageImpact(string? impact) =>
        (impact ?? "").Trim().ToLowerInvariant() switch
        {
            "minor" => Status.Degraded,
            "major" => Status.PartialOutage,
            "critical" => Status.MajorOutage,
            "maintenance" => Status.Maintenance,
            _ => Status.Operational,
        };

    private sealed class StatuspageIncidentsResponse
    {
        [JsonPropertyName("incidents")] public List<StatuspageIncidentEntry>? Incidents { get; set; }
    }

    private sealed class StatuspageIncidentEntry
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("impact")] public string? Impact { get; set; }
        [JsonPropertyName("created_at")] public DateTimeOffset? CreatedAt { get; set; }
        [JsonPropertyName("resolved_at")] public DateTimeOffset? ResolvedAt { get; set; }
    }

    // history.json — used only for the themeable uptime-bar colour config.
    private sealed class StatuspageHistory
    {
        [JsonPropertyName("page_status")] public StatuspageHistoryPageStatus? PageStatus { get; set; }
    }

    private sealed class StatuspageHistoryPageStatus
    {
        [JsonPropertyName("page")] public StatuspageHistoryPage? Page { get; set; }
    }

    private sealed class StatuspageHistoryPage
    {
        [JsonPropertyName("css_greens")] public string? CssGreens { get; set; }
        [JsonPropertyName("css_reds")] public string? CssReds { get; set; }
        [JsonPropertyName("css_no_data")] public string? CssNoData { get; set; }
    }

    // --- Better Stack ------------------------------------------------------

    /// <summary>
    /// Better Stack embeds ~90 days of per-resource daily uptime history in
    /// the same <c>index.json</c> the live parser reads, so the history import
    /// just re-fetches that document and turns every non-operational day into
    /// an interval. The same outage often shows up under several resources;
    /// that is intentional — <see cref="UptimeCalculator"/> merges overlapping
    /// intervals before summing downtime so it is not double-counted.
    /// </summary>
    private async Task<int> ImportBetterStackAsync(Provider provider, CancellationToken token)
    {
        var json = await _http.GetStringAsync(provider.FetchUrl, token).ConfigureAwait(false);
        var doc = BetterStackParser.Deserialize(json);
        if (doc?.Included is null) return 0;

        var intervals = new List<IncidentInterval>();
        DateTimeOffset? earliestDay = null;
        foreach (var item in doc.Included)
        {
            if (!string.Equals(item.Type, "status_page_resource", StringComparison.OrdinalIgnoreCase))
                continue;
            var attrs = item.Attributes;
            if (attrs?.StatusHistory is null) continue;
            var resourceName = BetterStackParser.ResourceName(attrs);

            foreach (var day in attrs.StatusHistory)
            {
                if (string.IsNullOrWhiteSpace(day.Day)) continue;
                if (!DateTimeOffset.TryParse(day.Day, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var dayStart))
                    continue;
                if (earliestDay is null || dayStart < earliestDay) earliestDay = dayStart;

                Status severity;
                DateTimeOffset end;
                if (day.DowntimeDuration > 0)
                {
                    severity = Status.MajorOutage;
                    end = dayStart.AddSeconds(Math.Min(day.DowntimeDuration, 86400));
                }
                else if (day.MaintenanceDuration > 0)
                {
                    severity = Status.Maintenance;
                    end = dayStart.AddSeconds(Math.Min(day.MaintenanceDuration, 86400));
                }
                else
                {
                    // A non-operational day with no recorded duration — mark a
                    // nominal one-hour window so it still shows in the timeline.
                    severity = BetterStackParser.MapState(day.Status);
                    if (severity is Status.Operational or Status.Unknown) continue;
                    end = dayStart.AddHours(1);
                }

                intervals.Add(new IncidentInterval
                {
                    IncidentId = $"bs-{provider.Id}-{item.Id}-{day.Day}",
                    ProviderId = provider.Id,
                    Title = string.IsNullOrEmpty(resourceName)
                        ? (day.Status ?? "incident")
                        : $"{resourceName}: {day.Status}",
                    Severity = severity,
                    Start = dayStart,
                    End = end,
                    Source = "import",
                });
            }
        }

        // Anchor SLA coverage at the start of the status_history span. Unlike
        // an incident archive (which only lists outages), Better Stack tells
        // us explicitly that the earlier days were observed and operational —
        // record that as an Operational-severity marker so UptimeCalculator
        // counts the span as covered. Operational intervals are ignored by the
        // downtime sum and the daily timeline, so this only affects coverage.
        if (earliestDay is not null)
        {
            intervals.Insert(0, new IncidentInterval
            {
                IncidentId = $"bs-{provider.Id}-coverage",
                ProviderId = provider.Id,
                Title = "(history coverage start)",
                Severity = Status.Operational,
                Start = earliestDay.Value,
                End = earliestDay.Value.AddDays(1),
                Source = "import",
            });
        }

        if (intervals.Count > 0) _incidents.Upsert(intervals);
        return intervals.Count;
    }

    // --- Google Cloud ------------------------------------------------------

    private async Task<int> ImportGoogleCloudAsync(Provider provider, CancellationToken token)
    {
        var json = await _http.GetStringAsync(provider.FetchUrl, token).ConfigureAwait(false);
        var incidents = JsonSerializer.Deserialize<List<GoogleIncident>>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (incidents is null) return 0;

        var tag = (provider.ServiceTag ?? "").Trim().ToLowerInvariant();
        var intervals = new List<IncidentInterval>();
        foreach (var inc in incidents)
        {
            if (inc.Begin is null) continue;
            if (!string.IsNullOrEmpty(tag) &&
                !(inc.AffectedProducts?.Any(p =>
                    (p.Title ?? "").ToLowerInvariant().Contains(tag)) ?? false))
                continue;

            intervals.Add(new IncidentInterval
            {
                IncidentId = "gcp-" + (inc.Id ?? inc.Number ?? Guid.NewGuid().ToString("N")),
                ProviderId = provider.Id,
                Title = inc.ExternalDesc ?? "",
                Severity = MapGoogleSeverity(inc.Severity),
                Start = inc.Begin.Value,
                End = inc.End,
                Source = "import",
            });
        }
        if (intervals.Count > 0) _incidents.Upsert(intervals);
        return intervals.Count;
    }

    private static Status MapGoogleSeverity(string? severity) =>
        (severity ?? "").Trim().ToLowerInvariant() switch
        {
            "high" => Status.MajorOutage,
            "medium" => Status.PartialOutage,
            "low" => Status.Degraded,
            _ => Status.Degraded,
        };

    private sealed class GoogleIncident
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("number")] public string? Number { get; set; }
        [JsonPropertyName("begin")] public DateTimeOffset? Begin { get; set; }
        [JsonPropertyName("end")] public DateTimeOffset? End { get; set; }
        [JsonPropertyName("external_desc")] public string? ExternalDesc { get; set; }
        [JsonPropertyName("severity")] public string? Severity { get; set; }
        [JsonPropertyName("affected_products")] public List<AffectedProduct>? AffectedProducts { get; set; }
    }

    private sealed class AffectedProduct
    {
        [JsonPropertyName("title")] public string? Title { get; set; }
    }

    // --- Azure RSS ---------------------------------------------------------

    private async Task<int> ImportAzureAsync(Provider provider, CancellationToken token)
    {
        var xml = await _http.GetStringAsync(provider.FetchUrl, token).ConfigureAwait(false);
        XDocument doc;
        try { doc = XDocument.Parse(xml); } catch { return 0; }
        var channel = doc.Root?.Element("channel");
        if (channel is null) return 0;

        var tag = (provider.ServiceTag ?? "").Trim().ToLowerInvariant();
        var intervals = new List<IncidentInterval>();

        foreach (var item in channel.Elements("item"))
        {
            var title = (item.Element("title")?.Value ?? "").Trim();
            var desc = item.Element("description")?.Value ?? "";
            var pub = item.Element("pubDate")?.Value ?? "";
            var guid = item.Element("guid")?.Value ?? title;
            var cats = item.Elements("category").Select(c => c.Value).ToArray();

            if (!string.IsNullOrEmpty(tag) &&
                !(title.ToLowerInvariant().Contains(tag) ||
                  desc.ToLowerInvariant().Contains(tag) ||
                  cats.Any(c => c.ToLowerInvariant().Contains(tag))))
                continue;

            if (!TryParseRssDate(pub, out var when)) continue;

            // Azure RSS doesn't expose explicit start/end pairs; treat each
            // entry as a 1-hour incident bounded by its publish time.
            var severity = AzureSeverityFromText(title, desc);
            if (severity == Status.Operational) continue;
            intervals.Add(new IncidentInterval
            {
                IncidentId = "azure-" + Sha256Short(guid),
                ProviderId = provider.Id,
                Title = title,
                Severity = severity,
                Start = when,
                End = when.AddHours(1),
                Source = "import",
            });
        }
        if (intervals.Count > 0) _incidents.Upsert(intervals);
        return intervals.Count;
    }

    private static Status AzureSeverityFromText(string title, string description)
    {
        var s = (title + " " + description).ToLowerInvariant();
        if (s.Contains("maintenance")) return Status.Maintenance;
        if (s.Contains("outage") || s.Contains("unavailable")) return Status.MajorOutage;
        if (s.Contains("degraded") || s.Contains("performance")) return Status.Degraded;
        if (s.Contains("issue") || s.Contains("impact")) return Status.PartialOutage;
        return Status.Operational;
    }

    // --- xAI RSS -----------------------------------------------------------

    private async Task<int> ImportXaiAsync(Provider provider, CancellationToken token)
    {
        var xml = await _http.GetStringAsync(provider.FetchUrl, token).ConfigureAwait(false);
        XDocument doc;
        try { doc = XDocument.Parse(xml); } catch { return 0; }
        var channel = doc.Root?.Element("channel");
        if (channel is null) return 0;

        var intervals = new List<IncidentInterval>();
        foreach (var item in channel.Elements("item"))
        {
            var title = (item.Element("title")?.Value ?? "").Trim();
            var desc = item.Element("description")?.Value ?? "";
            var pub = item.Element("pubDate")?.Value ?? "";
            var guid = item.Element("guid")?.Value ?? title;
            var cats = item.Elements("category").Select(c => (c.Value ?? "").ToLowerInvariant().Trim()).ToArray();

            if (!TryParseRssDate(pub, out var startAt)) continue;

            // xAI's feed marks every historical incident with categories
            // {available, resolved} — the *current* state, not the severity
            // during the incident. The active severity has to be inferred
            // from the title text itself.
            var severity = InferXaiSeverity(title, desc, cats);
            if (severity == Status.Operational) continue;

            // For resolved items the description embeds a "Resolved: <date>"
            // line; that becomes our End timestamp. Active items use null.
            DateTimeOffset? endAt = cats.Contains("resolved") ? ExtractXaiResolved(desc) : null;

            intervals.Add(new IncidentInterval
            {
                IncidentId = "xai-" + Sha256Short(guid),
                ProviderId = provider.Id,
                Title = title,
                Severity = severity,
                Start = startAt,
                End = endAt,
                Source = "import",
            });
        }
        if (intervals.Count > 0) _incidents.Upsert(intervals);
        return intervals.Count;
    }

    /// <summary>
    /// Derives an incident's active severity from the title (and description
    /// fallback). The feed's categories only encode lifecycle (active /
    /// resolved / available) for past entries, not how bad the outage was.
    /// Keywords were chosen from observed xAI incident titles.
    /// </summary>
    private static Status InferXaiSeverity(string title, string description, string[] categories)
    {
        // Live category overrides — when the feed itself flags an item with
        // an explicit severity, trust it.
        foreach (var c in categories)
        {
            switch (c)
            {
                case "maintenance": return Status.Maintenance;
                case "disruption": return Status.PartialOutage;
                case "degraded": return Status.Degraded;
            }
        }

        var t = title.ToLowerInvariant();
        var d = description.ToLowerInvariant();

        // Test fixtures we want to exclude from real SLA calculations.
        if (t.Contains("test+incident") || t.Contains("test incident")) return Status.Operational;

        if (t.Contains("maintenance") || d.Contains("severity: maintenance"))
            return Status.Maintenance;
        if (t.Contains("unavailable") || t.Contains("outage") ||
            t.Contains("is down") || t.Contains("not working"))
            return Status.MajorOutage;
        if (t.Contains("intermittent") || t.Contains("disruption") ||
            t.Contains("failure") || d.Contains("severity: disruption"))
            return Status.PartialOutage;
        if (t.Contains("elevated") || t.Contains("losing") ||
            t.Contains("errors") || t.Contains("slow") || t.Contains("delayed") ||
            d.Contains("severity: degraded"))
            return Status.Degraded;

        // Anything left is an unknown-but-recorded incident; treat as
        // Degraded so it shows up in the timeline but doesn't penalise the
        // SLA (Degraded is excluded from SLA arithmetic by default).
        return Status.Degraded;
    }

    private static DateTimeOffset? ExtractXaiResolved(string description)
    {
        // The description embeds HTML like "<p>Resolved: Tue, 24 Mar 2026 13:35:26 GMT</p>".
        const string marker = "Resolved:";
        var idx = description.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var rest = description.Substring(idx + marker.Length);
        var end = rest.IndexOf('<');
        var candidate = (end > 0 ? rest.Substring(0, end) : rest).Trim();
        return TryParseRssDate(candidate, out var when) ? when : null;
    }

    // --- Helpers -----------------------------------------------------------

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

    private static string Sha256Short(string input)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes, 0, 8);
    }

    public void Dispose() => _http.Dispose();
}
