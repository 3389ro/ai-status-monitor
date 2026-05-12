using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>
/// Computes SLA percentages and sparkline timelines from the persistent
/// <see cref="IncidentLog"/>. SLA = (1 − merged_outage_time / window). By
/// default only "true" outages count toward the SLA penalty (Partial Outage
/// + Major Outage) — Degraded performance and Maintenance are surfaced in
/// the sparkline but excluded from the headline %, matching industry SLA
/// reporting practice.
/// </summary>
public sealed class UptimeCalculator
{
    public static readonly TimeSpan Window24h = TimeSpan.FromHours(24);
    public static readonly TimeSpan Window7d = TimeSpan.FromDays(7);
    public static readonly TimeSpan Window30d = TimeSpan.FromDays(30);
    public static readonly TimeSpan Window90d = TimeSpan.FromDays(90);

    /// <summary>
    /// A window is reported as "insufficient history" when our oldest known
    /// data point covers less than this fraction of the requested window.
    /// Default 0.8 → we need at least 80% of the window covered before
    /// publishing a number.
    /// </summary>
    public const double MinCoverageFraction = 0.8;

    private readonly IncidentLog _incidents;
    private readonly ConfigStore _config;

    /// <summary>
    /// Severities that count as downtime in SLA arithmetic. Industry default:
    /// only outages. Degraded performance, maintenance and unknown states
    /// are reported in the sparkline but do not deduct from uptime %.
    /// </summary>
    public HashSet<Status> SlaDowntimeSeverities { get; } = new()
    {
        Status.PartialOutage,
        Status.MajorOutage,
    };

    public UptimeCalculator(IncidentLog incidents, ConfigStore config)
    {
        _incidents = incidents;
        _config = config;
    }

    /// <summary>
    /// Returns the timestamp of the earliest data point we have for this
    /// provider, taking into account both imported incident intervals and
    /// the recorded "first seen" timestamp from live observations.
    /// </summary>
    private DateTimeOffset? EarliestCoverage(string providerId)
    {
        DateTimeOffset? earliest = null;
        var firstSeen = _config.Get().ProviderFirstSeen;
        if (firstSeen.TryGetValue(providerId, out var seen)) earliest = seen;

        var earliestImport = _incidents.All()
            .Where(i => i.ProviderId == providerId)
            .Select(i => i.Start)
            .Cast<DateTimeOffset?>()
            .Min();
        if (earliestImport is not null && (earliest is null || earliestImport < earliest))
            earliest = earliestImport;
        return earliest;
    }

    /// <summary>
    /// SLA percentage (0–100) for a provider over the supplied window, or
    /// <c>null</c> when our recorded data does not cover enough of the
    /// window to honestly publish a number. Overlapping intervals are
    /// merged before computing downtime so an incident covered twice does
    /// not double-count.
    /// </summary>
    public double? Compute(string providerId, Status currentStatus, TimeSpan window)
    {
        var now = DateTimeOffset.UtcNow;
        return ComputeRange(providerId, currentStatus, now - window, now);
    }

    /// <summary>
    /// SLA for the period immediately preceding the supplied window — used
    /// for trend arrows ("did the SLA improve vs the previous 7 days?").
    /// Returns null when our recorded data does not cover at least 80% of
    /// the previous window.
    /// </summary>
    public double? ComputePrevious(string providerId, Status currentStatus, TimeSpan window)
    {
        var now = DateTimeOffset.UtcNow;
        var end = now - window;
        var start = end - window;
        // For the previous period the live currentStatus is irrelevant —
        // pass Operational so the "fold the live downtime into the tail"
        // branch is skipped.
        return ComputeRange(providerId, Status.Operational, start, end);
    }

    /// <summary>
    /// Core SLA arithmetic over an arbitrary [start, end) range. Centralises
    /// the coverage check and interval merging so <see cref="Compute"/> and
    /// <see cref="ComputePrevious"/> stay in sync.
    /// </summary>
    private double? ComputeRange(string providerId, Status currentStatus,
        DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start) return null;
        var range = end - start;

        // Honesty check: do we even have data going back far enough?
        var earliest = EarliestCoverage(providerId);
        if (earliest is null) return null;
        var coveredFromStart = earliest.Value > start ? earliest.Value : start;
        var coveredTicks = (end - coveredFromStart).Ticks;
        var requiredTicks = (long)(range.Ticks * MinCoverageFraction);
        if (coveredTicks < requiredTicks) return null;

        var intervals = _incidents.InWindow(providerId, start, end)
            .Where(i => SlaDowntimeSeverities.Contains(i.Severity))
            .Select(i => Clip(i, start, end))
            .Where(p => p.end > p.start)
            .ToList();

        // Fold the live state into the calculation when we're currently in
        // downtime and the most-recent recorded interval doesn't already
        // cover "now" (only relevant when end == now).
        var now = DateTimeOffset.UtcNow;
        if (end >= now.AddSeconds(-1) &&
            SlaDowntimeSeverities.Contains(currentStatus) &&
            !intervals.Any(p => p.end >= now.AddMinutes(-1)))
        {
            intervals.Add((Max(start, now.AddMinutes(-1)), now));
        }

        var totalTicks = range.Ticks;
        var downTicks = MergedTicks(intervals);

        if (totalTicks <= 0) return 100.0;
        var uptime = 100.0 * (totalTicks - downTicks) / totalTicks;
        return Math.Round(Math.Clamp(uptime, 0.0, 100.0), 2);
    }

    /// <summary>
    /// Returns one <see cref="Status"/> per day for a 90-day window,
    /// ordered oldest-to-newest. Each bucket is set to the worst severity
    /// observed during that calendar day; days that fall before the very
    /// first recorded interval for the provider are flagged as
    /// <see cref="Status.Unknown"/> (rendered grey in the UI).
    /// </summary>
    public IReadOnlyList<Status> DailyTimeline(string providerId, int days = 90)
    {
        var now = DateTimeOffset.UtcNow;
        var todayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var firstDayStart = todayStart.AddDays(-(days - 1));
        var windowEnd = todayStart.AddDays(1);

        var intervals = _incidents.InWindow(providerId, firstDayStart, windowEnd)
            .Where(i => i.Severity != Status.Operational)
            .ToList();
        var earliestKnown = intervals.Count > 0
            ? intervals.Min(i => i.Start)
            : (DateTimeOffset?)null;

        var result = new Status[days];
        for (int d = 0; d < days; d++)
        {
            var dayStart = firstDayStart.AddDays(d);
            var dayEnd = dayStart.AddDays(1);

            // No observation history yet for this day — render grey.
            if (earliestKnown is null || dayEnd <= earliestKnown.Value)
            {
                result[d] = Status.Unknown;
                continue;
            }

            var worst = Status.Operational;
            foreach (var i in intervals)
            {
                var effectiveEnd = i.End ?? now;
                if (effectiveEnd <= dayStart || i.Start >= dayEnd) continue;
                if (Severity(i.Severity) > Severity(worst)) worst = i.Severity;
            }
            result[d] = worst;
        }
        return result;
    }

    /// <summary>
    /// Clamps an interval into the window and returns its start/end as a
    /// plain tuple. Open intervals (End == null) are closed at "now".
    /// </summary>
    private static (DateTimeOffset start, DateTimeOffset end) Clip(IncidentInterval i,
        DateTimeOffset windowStart, DateTimeOffset windowEnd)
    {
        var s = i.Start < windowStart ? windowStart : i.Start;
        var e = i.End ?? windowEnd;
        if (e > windowEnd) e = windowEnd;
        return (s, e);
    }

    /// <summary>
    /// Merges potentially-overlapping intervals and returns the total covered
    /// ticks. Standard sweep-line algorithm.
    /// </summary>
    private static long MergedTicks(List<(DateTimeOffset start, DateTimeOffset end)> intervals)
    {
        if (intervals.Count == 0) return 0;
        intervals.Sort((a, b) => a.start.CompareTo(b.start));

        long total = 0;
        var curStart = intervals[0].start;
        var curEnd = intervals[0].end;

        for (int i = 1; i < intervals.Count; i++)
        {
            var (s, e) = intervals[i];
            if (s <= curEnd)
            {
                if (e > curEnd) curEnd = e;
            }
            else
            {
                total += (curEnd - curStart).Ticks;
                curStart = s;
                curEnd = e;
            }
        }
        total += (curEnd - curStart).Ticks;
        return total;
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static int Severity(Status s) => s switch
    {
        Status.MajorOutage => 5,
        Status.PartialOutage => 4,
        Status.Degraded => 3,
        Status.Maintenance => 2,
        Status.Unknown => 1,
        _ => 0,
    };
}
