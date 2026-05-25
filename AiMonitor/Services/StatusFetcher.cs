using System.IO;
using System.Net.Http;
using AiMonitor.Models;
using AiMonitor.Services.Parsers;

namespace AiMonitor.Services;

/// <summary>
/// Cached snapshot of every enabled provider status. The same shape is
/// returned by the HTTP API and consumed by the UI.
/// </summary>
public sealed class StatusSnapshot
{
    public DateTimeOffset? GeneratedAt { get; init; }
    public IReadOnlyList<ProviderStatus> Statuses { get; init; } = Array.Empty<ProviderStatus>();
    public IReadOnlyDictionary<Status, int> Summary { get; init; } = EmptySummary();

    public static IReadOnlyDictionary<Status, int> EmptySummary() => new Dictionary<Status, int>
    {
        [Status.Operational] = 0,
        [Status.Degraded] = 0,
        [Status.PartialOutage] = 0,
        [Status.MajorOutage] = 0,
        [Status.Maintenance] = 0,
        [Status.Unknown] = 0,
    };
}

/// <summary>
/// Orchestrates periodic polling of provider status endpoints. Exposes a
/// snapshot, a Refreshed event for the UI, and a manual refresh trigger.
/// </summary>
public sealed class StatusFetcher : IAsyncDisposable
{
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(15);
    private const long MaxBodyBytes = 5 * 1024 * 1024;
    private const string UserAgent = "AIStatusMonitor/1.0 (+https://localhost)";

    private readonly ConfigStore _config;
    private readonly ProviderRegistry _registry;
    private readonly HistoryLog _history;
    private readonly IncidentLog _incidents;
    private readonly Notifier _notifier;
    private readonly WebhookSender _webhook;
    private readonly ToastNotifier _toast;
    private readonly HttpClient _http;

    /// <summary>
    /// Raised on every status transition, irrespective of severity. The
    /// dashboard re-paints the tray icon when this fires.
    /// </summary>
    public event EventHandler<ProviderStatus>? Transition;

    private readonly object _gate = new();
    private StatusSnapshot _snapshot = new();
    private readonly SemaphoreSlim _trigger = new(0, 1);
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;

    public event EventHandler<StatusSnapshot>? Refreshed;

    public StatusFetcher(ConfigStore config, ProviderRegistry registry,
        HistoryLog history, IncidentLog incidents, Notifier notifier,
        WebhookSender webhook, ToastNotifier toast)
    {
        _config = config;
        _registry = registry;
        _history = history;
        _incidents = incidents;
        _notifier = notifier;
        _webhook = webhook;
        _toast = toast;
        _http = new HttpClient { Timeout = HttpTimeout };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/xml");
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/xml");
    }

    public StatusSnapshot Snapshot()
    {
        lock (_gate) return _snapshot;
    }

    public void Start()
    {
        if (_loopTask is not null) return;
        _loopCts = new CancellationTokenSource();
        _loopTask = Task.Run(() => Loop(_loopCts.Token));
    }

    public void RefreshNow()
    {
        // Non-blocking: drop the request if one is already queued.
        if (_trigger.CurrentCount == 0)
        {
            try { _trigger.Release(); } catch (SemaphoreFullException) { }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _loopCts?.Cancel();
        if (_loopTask is not null)
        {
            try { await _loopTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        _http.Dispose();
        _trigger.Dispose();
        _loopCts?.Dispose();
    }

    private async Task Loop(CancellationToken token)
    {
        await RefreshOnce(token).ConfigureAwait(false);
        while (!token.IsCancellationRequested)
        {
            var interval = TimeSpan.FromSeconds(_config.Get().RefreshSeconds);
            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var delayTask = Task.Delay(interval, delayCts.Token);
            var triggerTask = _trigger.WaitAsync(token);
            var winner = await Task.WhenAny(delayTask, triggerTask).ConfigureAwait(false);

            // Whichever raced first, cancel the other to free resources.
            if (winner == triggerTask)
            {
                delayCts.Cancel();
            }
            if (token.IsCancellationRequested) break;

            await RefreshOnce(token).ConfigureAwait(false);
        }
    }

    private async Task RefreshOnce(CancellationToken token)
    {
        var cfg = _config.Get();
        var enabled = cfg.EnabledProviders.ToHashSet();
        var selected = _registry.All.Where(p => enabled.Contains(p.Id)).ToList();

        var tasks = selected.Select(p => FetchOne(p, token)).ToArray();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var ordered = results.OrderBy(r => r.ProviderName, StringComparer.OrdinalIgnoreCase).ToList();
        var summary = StatusSnapshot.EmptySummary().ToDictionary(kv => kv.Key, kv => 0);
        foreach (var r in ordered) summary[r.Status]++;

        var next = new StatusSnapshot
        {
            GeneratedAt = DateTimeOffset.UtcNow,
            Statuses = ordered,
            Summary = summary,
        };

        StatusSnapshot previous;
        lock (_gate)
        {
            previous = _snapshot;
            _snapshot = next;
        }

        // Detect transitions and notify outside the lock.
        var prevById = previous.Statuses.ToDictionary(s => s.ProviderId);
        foreach (var current in next.Statuses)
        {
            if (!prevById.TryGetValue(current.ProviderId, out var prev)) continue;
            if (prev.Status == current.Status) continue;

            _history.RecordTransition(prev, current);
            RecordLiveInterval(prev, current);
            _toast.OnTransition(prev, current);
            _ = _webhook.OnTransitionAsync(prev, current);
            Transition?.Invoke(this, current);

            if (prev.Status == Status.Operational && current.Status.IsNonOperational())
            {
                _notifier.OnDowngrade(prev, current);
            }
        }

        Refreshed?.Invoke(this, next);
    }

    /// <summary>
    /// Translates a status transition into <see cref="IncidentLog"/> updates
    /// so the SLA computation reflects what we observe between polls in
    /// addition to what was imported from the provider's archive.
    /// </summary>
    private void RecordLiveInterval(ProviderStatus prev, ProviderStatus next)
    {
        var now = DateTimeOffset.UtcNow;

        // Closing the previously open live interval (if any).
        if (prev.Status != Status.Operational)
        {
            var open = _incidents.LatestOpenLive(prev.ProviderId);
            if (open is not null) _incidents.Close(open, now);
        }

        // Opening a fresh live interval when the new state is non-operational.
        if (next.Status != Status.Operational)
        {
            _incidents.Upsert(new[]
            {
                new IncidentInterval
                {
                    IncidentId = $"live-{next.ProviderId}-{now.ToUnixTimeSeconds()}",
                    ProviderId = next.ProviderId,
                    Title = string.IsNullOrEmpty(next.IncidentTitle)
                        ? next.Description
                        : next.IncidentTitle,
                    Severity = next.Status,
                    Start = now,
                    End = null,
                    Source = "live",
                },
            });
        }
    }

    private async Task<ProviderStatus> FetchOne(Provider provider, CancellationToken token)
    {
        // Providers with no machine-readable endpoint are short-circuited —
        // there is nothing to fetch, and recording a "first seen" timestamp
        // would let the SLA logic eventually publish a number we have no real
        // data behind.
        if (provider.Parser == ParserKind.Unsupported)
            return ProviderStatus.Unknown(provider, UnsupportedParser.Reason);

        try
        {
            using var resp = await _http.GetAsync(provider.FetchUrl,
                HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return ProviderStatus.Unknown(provider, $"fetch failed: http {(int)resp.StatusCode}");

            // First successful network response = "we now have eyes on this
            // provider". Used by the SLA logic to decide whether long-window
            // percentages can honestly be reported.
            _config.RecordFirstSeen(provider.Id, DateTimeOffset.UtcNow);

            await using var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var limited = new MemoryStream();
            var buffer = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
            {
                if (limited.Length + read > MaxBodyBytes)
                    return ProviderStatus.Unknown(provider, "fetch failed: body exceeds 5 MiB");
                limited.Write(buffer, 0, read);
            }
            var body = System.Text.Encoding.UTF8.GetString(limited.ToArray());

            var parser = ParserFactory.For(provider.Parser);
            return parser.Parse(provider, body);
        }
        catch (OperationCanceledException)
        {
            return ProviderStatus.Unknown(provider, "fetch cancelled");
        }
        catch (Exception ex)
        {
            return ProviderStatus.Unknown(provider, "fetch failed: " + ex.Message);
        }
    }
}
