using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using AiMonitor.Models;
using AiMonitor.Services;

namespace AiMonitor.Api;

/// <summary>
/// Embedded HTTP backend exposed on <c>127.0.0.1:&lt;port&gt;</c>. Uses
/// <see cref="HttpListener"/> so there is no Kestrel/ASP.NET dependency to
/// drag into the desktop app. Authentication, rate limiting and IP access
/// control are layered as middleware around every request.
/// </summary>
public sealed class ApiServer : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Endpoints reachable without authentication.</summary>
    private static readonly HashSet<string> PublicPaths = new(StringComparer.Ordinal)
    {
        "/api/health",
        "/api/openapi.json",
        "/docs",
        "/docs/",
    };

    private readonly ConfigStore _config;
    private readonly ProviderRegistry _registry;
    private readonly StatusFetcher _fetcher;
    private readonly HistoryLog _history;
    private readonly IncidentLog _incidents;
    private readonly UptimeCalculator _uptime;
    private readonly RateLimiter _rateLimiter = new();

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _runTask;

    public bool IsRunning => _listener is { IsListening: true };

    public event EventHandler? StateChanged;

    public ApiServer(ConfigStore config, ProviderRegistry registry,
        StatusFetcher fetcher, HistoryLog history,
        IncidentLog incidents, UptimeCalculator uptime)
    {
        _config = config;
        _registry = registry;
        _fetcher = fetcher;
        _history = history;
        _incidents = incidents;
        _uptime = uptime;

        // React to runtime config changes that affect the server itself.
        _config.Changed += async (_, _) => await ApplyConfigAsync().ConfigureAwait(false);
    }

    /// <summary>Start the listener if the API is enabled in configuration.</summary>
    public void Start()
    {
        if (IsRunning) return;
        if (!_config.Get().Api.Enabled) return;

        var port = _config.Get().Port;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _cts = new CancellationTokenSource();
        _runTask = Task.Run(() => AcceptLoop(_cts!.Token));
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stop the listener (no-op if already stopped).</summary>
    public async Task StopAsync()
    {
        if (!IsRunning) return;
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* ignored */ }
        if (_runTask is not null)
        {
            try { await _runTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        _listener?.Close();
        _listener = null;
        _runTask = null;
        _cts?.Dispose();
        _cts = null;
        _rateLimiter.Reset();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Re-evaluate the runtime state against the current configuration.
    /// Restarts the listener when the enabled flag or port changes.
    /// </summary>
    public async Task ApplyConfigAsync()
    {
        var cfg = _config.Get();
        var wantsEnabled = cfg.Api.Enabled;
        var currentPort = _listener?.Prefixes.FirstOrDefault()?.Split(':').LastOrDefault()?.TrimEnd('/');
        var portChanged = currentPort is not null && currentPort != cfg.Port.ToString();

        if (IsRunning && (!wantsEnabled || portChanged))
        {
            await StopAsync().ConfigureAwait(false);
        }
        if (!IsRunning && wantsEnabled)
        {
            Start();
        }
        _rateLimiter.Reset();
    }

    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    // --- Request loop ------------------------------------------------------

    private async Task AcceptLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener!.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException) { break; }
            catch (ObjectDisposedException) { break; }

            _ = Task.Run(() => Handle(ctx), token);
        }
    }

    private async Task Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var resp = ctx.Response;

        resp.Headers.Add("Access-Control-Allow-Origin", "*");
        resp.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
        resp.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Authorization");
        resp.Headers.Add("Cache-Control", "no-store");

        try
        {
            if (req.HttpMethod == "OPTIONS")
            {
                resp.StatusCode = 204;
                return;
            }

            var api = _config.Get().Api;
            var path = req.Url?.AbsolutePath ?? "/";
            var clientIp = req.RemoteEndPoint?.Address.ToString() ?? "";

            // --- Middleware 1: IP access control ---------------------------
            if (api.IpWhitelist.Count > 0 && !api.IpWhitelist.Contains(clientIp))
            {
                await WriteJson(resp, 403, new { error = "ip not whitelisted" });
                return;
            }
            if (api.IpBlacklist.Contains(clientIp))
            {
                await WriteJson(resp, 403, new { error = "ip blocked" });
                return;
            }

            // --- Middleware 2: rate limit ---------------------------------
            if (api.RateLimitEnabled && !_rateLimiter.TryAcquire(clientIp, api.RateLimitPerMinute))
            {
                resp.Headers.Add("Retry-After", "60");
                await WriteJson(resp, 429, new { error = "rate limit exceeded" });
                return;
            }

            // --- Middleware 3: bearer token auth --------------------------
            if (api.RequireToken && !IsPublicPath(path))
            {
                var auth = req.Headers["Authorization"] ?? "";
                if (!auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
                    !TimingSafeEquals(auth.AsSpan(7).Trim(), api.Token))
                {
                    resp.Headers.Add("WWW-Authenticate", "Bearer");
                    await WriteJson(resp, 401, new { error = "missing or invalid bearer token" });
                    return;
                }
            }

            // --- Routing --------------------------------------------------
            switch ((req.HttpMethod, path))
            {
                case ("GET", "/"):
                case ("GET", "/docs"):
                case ("GET", "/docs/"): await WriteHtml(resp, 200, SwaggerUi.Html); break;
                case ("GET", "/api/openapi.json"): await WriteRawJson(resp, 200, OpenApiSpec.Generate(_config.Get().Port)); break;

                case ("GET", "/api/health"): await WriteJson(resp, 200, new { ok = true, time = DateTimeOffset.UtcNow }); break;
                case ("GET", "/api/status"): await HandleStatus(resp); break;
                case ("GET", "/api/providers"): await HandleProviders(resp); break;
                case ("POST", "/api/providers/enabled"): await HandleEnabled(req, resp); break;
                case ("GET", "/api/config"): await WriteJson(resp, 200, _config.Get()); break;
                case ("POST", "/api/config"): await HandleConfigPost(req, resp); break;
                case ("POST", "/api/refresh-now"): _fetcher.RefreshNow(); await WriteJson(resp, 202, new { status = "queued" }); break;
                case ("GET", "/api/history"): await WriteJson(resp, 200, new { events = _history.All() }); break;

                case ("GET", "/api/sla"): await HandleSlaAll(resp); break;
                case ("GET", "/api/diagnostics"): await HandleDiagnostics(resp); break;

                default:
                    if (req.HttpMethod == "GET" && path.StartsWith("/api/sla/", StringComparison.Ordinal))
                    {
                        var pid = path.Substring("/api/sla/".Length);
                        await HandleSlaForProvider(resp, pid);
                    }
                    else if (req.HttpMethod == "GET" && path.StartsWith("/api/incidents/", StringComparison.Ordinal))
                    {
                        var pid = path.Substring("/api/incidents/".Length);
                        await HandleIncidentsForProvider(resp, pid);
                    }
                    else if (req.HttpMethod == "GET" && path == "/api/incidents")
                    {
                        await HandleIncidentsAll(resp);
                    }
                    else if (req.HttpMethod == "GET" && path.StartsWith("/api/components/", StringComparison.Ordinal))
                    {
                        var pid = path.Substring("/api/components/".Length);
                        await HandleComponentsForProvider(resp, pid);
                    }
                    else
                    {
                        await WriteJson(resp, 404, new { error = "not found" });
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            try { await WriteJson(resp, 500, new { error = ex.Message }); }
            catch { /* ignored */ }
        }
        finally
        {
            try { resp.Close(); } catch { /* ignored */ }
        }
    }

    private static bool IsPublicPath(string path) => PublicPaths.Contains(path);

    /// <summary>Constant-time string comparison for the bearer token check.</summary>
    private static bool TimingSafeEquals(ReadOnlySpan<char> a, string b)
    {
        if (a.Length != b.Length) return false;
        var diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }

    // --- Route handlers ----------------------------------------------------

    private async Task HandleStatus(HttpListenerResponse resp)
    {
        var snap = _fetcher.Snapshot();
        var payload = new
        {
            generated_at = snap.GeneratedAt,
            summary = snap.Summary.ToDictionary(kv => kv.Key.Label(), kv => kv.Value),
            statuses = snap.Statuses,
        };
        await WriteJson(resp, 200, payload);
    }

    private async Task HandleProviders(HttpListenerResponse resp)
    {
        var enabled = _config.Get().EnabledProviders.ToHashSet();
        var providers = _registry.All.Select(p => new
        {
            id = p.Id,
            name = p.Name,
            status_url = p.StatusUrl,
            @default = p.IsDefault,
            enabled = enabled.Contains(p.Id),
        });
        await WriteJson(resp, 200, new { providers });
    }

    private async Task HandleEnabled(HttpListenerRequest req, HttpListenerResponse resp)
    {
        var body = await ReadBody(req).ConfigureAwait(false);
        EnabledRequest? envelope;
        try { envelope = JsonSerializer.Deserialize<EnabledRequest>(body); }
        catch (JsonException) { await WriteJson(resp, 400, new { error = "invalid JSON" }); return; }

        var ids = envelope?.Enabled ?? new List<string>();
        foreach (var id in ids)
        {
            if (!_registry.Exists(id))
            {
                await WriteJson(resp, 400, new { error = $"unknown provider id: {id}" });
                return;
            }
        }
        var cfg = _config.SetEnabledProviders(ids);
        _fetcher.RefreshNow();
        await WriteJson(resp, 200, cfg);
    }

    /// <summary>
    /// Per-provider diagnostic snapshot — useful when investigating why a
    /// provider shows insufficient history. Reveals first-seen timestamp,
    /// imported incident counts and reach of recorded data.
    /// </summary>
    private async Task HandleDiagnostics(HttpListenerResponse resp)
    {
        var cfg = _config.Get();
        var allIncidents = _incidents.All();
        var snap = _fetcher.Snapshot();

        var report = _registry.All.Select(p =>
        {
            var inc = allIncidents.Where(i => i.ProviderId == p.Id).ToList();
            cfg.ProviderFirstSeen.TryGetValue(p.Id, out var firstSeen);
            var observed = snap.Statuses.FirstOrDefault(s => s.ProviderId == p.Id);
            return new
            {
                provider_id = p.Id,
                provider_name = p.Name,
                parser = p.Parser.ToString(),
                enabled = cfg.EnabledProviders.Contains(p.Id),
                first_seen_at = firstSeen == default ? (DateTimeOffset?)null : firstSeen,
                imported = cfg.ImportedHistoryProviders.Contains(p.Id),
                incident_count = inc.Count,
                earliest_incident = inc.Count > 0 ? (DateTimeOffset?)inc.Min(i => i.Start) : null,
                latest_incident = inc.Count > 0 ? (DateTimeOffset?)inc.Max(i => i.Start) : null,
                current_status = observed?.Status.Label() ?? "(not observed)",
                fetch_error = observed?.FetchError ?? "",
                component_count = observed?.Components.Count ?? 0,
            };
        });

        await WriteJson(resp, 200, new
        {
            generated_at = DateTimeOffset.UtcNow,
            providers = report,
        });
    }

    private async Task HandleSlaAll(HttpListenerResponse resp)
    {
        var snap = _fetcher.Snapshot();
        var providers = snap.Statuses.Select(s => BuildSlaEntry(s.ProviderId, s.ProviderName, s.Status));
        await WriteJson(resp, 200, new
        {
            generated_at = DateTimeOffset.UtcNow,
            sla_excludes = new[] { "Degraded", "Maintenance", "Unknown" },
            providers,
        });
    }

    private async Task HandleSlaForProvider(HttpListenerResponse resp, string providerId)
    {
        var provider = _registry.Get(providerId);
        if (provider is null)
        {
            await WriteJson(resp, 404, new { error = $"unknown provider id: {providerId}" });
            return;
        }
        var snap = _fetcher.Snapshot();
        var observed = snap.Statuses.FirstOrDefault(s => s.ProviderId == providerId)?.Status
                       ?? AiMonitor.Models.Status.Unknown;
        await WriteJson(resp, 200, BuildSlaEntry(provider.Id, provider.Name, observed));
    }

    private object BuildSlaEntry(string providerId, string providerName, AiMonitor.Models.Status observed)
    {
        var h24 = _uptime.Compute(providerId, observed, UptimeCalculator.Window24h);
        var d7 = _uptime.Compute(providerId, observed, UptimeCalculator.Window7d);
        var d30 = _uptime.Compute(providerId, observed, UptimeCalculator.Window30d);
        var d90 = _uptime.Compute(providerId, observed, UptimeCalculator.Window90d);
        var prev7 = _uptime.ComputePrevious(providerId, observed, UptimeCalculator.Window7d);
        var prev30 = _uptime.ComputePrevious(providerId, observed, UptimeCalculator.Window30d);
        var prev90 = _uptime.ComputePrevious(providerId, observed, UptimeCalculator.Window90d);

        return new
        {
            provider_id = providerId,
            provider_name = providerName,
            current_status = observed.Label(),
            // Nullable values are serialised as JSON `null` when our data
            // doesn't cover at least 80% of the lookback window — never as
            // a misleading 100%.
            windows = new { h24, d7, d30, d90 },
            // Trend = current - previous (in percentage points). Null when
            // either side of the comparison lacks coverage.
            trend = new
            {
                d7 = Delta(d7, prev7),
                d30 = Delta(d30, prev30),
                d90 = Delta(d90, prev90),
            },
            // Raw previous-period SLAs so clients can plot their own arrows.
            previous = new { d7 = prev7, d30 = prev30, d90 = prev90 },
        };
    }

    private static double? Delta(double? current, double? previous) =>
        current.HasValue && previous.HasValue
            ? Math.Round(current.Value - previous.Value, 2)
            : (double?)null;

    private async Task HandleIncidentsAll(HttpListenerResponse resp)
    {
        await WriteJson(resp, 200, new { incidents = _incidents.All() });
    }

    private async Task HandleIncidentsForProvider(HttpListenerResponse resp, string providerId)
    {
        if (!_registry.Exists(providerId))
        {
            await WriteJson(resp, 404, new { error = $"unknown provider id: {providerId}" });
            return;
        }
        var all = _incidents.All().Where(i => i.ProviderId == providerId).ToList();
        await WriteJson(resp, 200, new { provider_id = providerId, incidents = all });
    }

    private async Task HandleComponentsForProvider(HttpListenerResponse resp, string providerId)
    {
        if (!_registry.Exists(providerId))
        {
            await WriteJson(resp, 404, new { error = $"unknown provider id: {providerId}" });
            return;
        }
        var snap = _fetcher.Snapshot();
        var status = snap.Statuses.FirstOrDefault(s => s.ProviderId == providerId);
        await WriteJson(resp, 200, new
        {
            provider_id = providerId,
            components = status?.Components ?? new List<Models.ComponentStatus>(),
        });
    }

    private async Task HandleConfigPost(HttpListenerRequest req, HttpListenerResponse resp)
    {
        var body = await ReadBody(req).ConfigureAwait(false);
        AppConfig? next;
        try { next = JsonSerializer.Deserialize<AppConfig>(body); }
        catch (JsonException) { await WriteJson(resp, 400, new { error = "invalid JSON" }); return; }

        if (next is null) { await WriteJson(resp, 400, new { error = "empty body" }); return; }

        foreach (var id in next.EnabledProviders)
        {
            if (!_registry.Exists(id))
            {
                await WriteJson(resp, 400, new { error = $"unknown provider id: {id}" });
                return;
            }
        }
        var applied = _config.Update(next);
        _fetcher.RefreshNow();
        await WriteJson(resp, 200, applied);
    }

    // --- HTTP helpers ------------------------------------------------------

    private static async Task<string> ReadBody(HttpListenerRequest req)
    {
        using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static async Task WriteJson(HttpListenerResponse resp, int status, object payload)
    {
        resp.StatusCode = status;
        resp.ContentType = "application/json; charset=utf-8";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
    }

    private static async Task WriteRawJson(HttpListenerResponse resp, int status, string json)
    {
        resp.StatusCode = status;
        resp.ContentType = "application/json; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(json);
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
    }

    private static async Task WriteHtml(HttpListenerResponse resp, int status, string html)
    {
        resp.StatusCode = status;
        resp.ContentType = "text/html; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(html);
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
    }

    private sealed class EnabledRequest
    {
        [System.Text.Json.Serialization.JsonPropertyName("enabled")]
        public List<string>? Enabled { get; set; }
    }
}
