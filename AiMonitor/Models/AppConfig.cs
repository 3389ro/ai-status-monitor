using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace AiMonitor.Models;

/// <summary>
/// All user-tunable settings. Serialised to %APPDATA%\AIStatusMonitor\config.json
/// and surfaced through the HTTP API.
/// </summary>
public sealed class AppConfig
{
    public const int DefaultPort = 12100;
    public const int DefaultRefreshSeconds = 60;
    public const int MinPort = 1024;
    public const int MaxPort = 65535;
    public const int MinRefreshSeconds = 15;
    public const int MaxRefreshSeconds = 3600;
    public const int DefaultRateLimitPerMinute = 60;

    [JsonPropertyName("port")]
    public int Port { get; set; } = DefaultPort;

    [JsonPropertyName("refresh_seconds")]
    public int RefreshSeconds { get; set; } = DefaultRefreshSeconds;

    [JsonPropertyName("always_on_top")]
    public bool AlwaysOnTop { get; set; }

    [JsonPropertyName("sticky_mode")]
    public bool StickyMode { get; set; }

    [JsonPropertyName("sound_enabled")]
    public bool SoundEnabled { get; set; } = true;

    /// <summary>Show Windows toast notifications on status transitions.</summary>
    [JsonPropertyName("toast_enabled")]
    public bool ToastEnabled { get; set; } = true;

    /// <summary>Auto-start the app on Windows login (writes HKCU\Software\Microsoft\Windows\CurrentVersion\Run).</summary>
    [JsonPropertyName("start_with_windows")]
    public bool StartWithWindows { get; set; }

    /// <summary>Optional outbound webhook (Slack/Discord/Teams/Zapier compatible).</summary>
    [JsonPropertyName("webhook_url")]
    public string WebhookUrl { get; set; } = "";

    /// <summary>Whether the configured webhook URL is invoked on transitions.</summary>
    [JsonPropertyName("webhook_enabled")]
    public bool WebhookEnabled { get; set; }

    [JsonPropertyName("enabled_providers")]
    public List<string> EnabledProviders { get; set; } = new()
    {
        "openai", "anthropic", "google_aistudio",
    };

    /// <summary>UI language code (ISO 639-1). Defaults to English.</summary>
    [JsonPropertyName("language")]
    public string Language { get; set; } = "en";

    /// <summary>
    /// Providers whose historical incidents have already been back-filled
    /// at startup. Prevents importing the same incidents on every launch.
    /// </summary>
    [JsonPropertyName("imported_history_providers")]
    public List<string> ImportedHistoryProviders { get; set; } = new();

    /// <summary>
    /// Timestamp of the first successful observation per provider. Used as
    /// the lower bound of "data we actually have" when deciding whether an
    /// SLA percentage over a given window can honestly be reported, or
    /// whether the window should be shown as "—" (insufficient history).
    /// </summary>
    [JsonPropertyName("provider_first_seen")]
    public Dictionary<string, DateTimeOffset> ProviderFirstSeen { get; set; } = new();

    /// <summary>Embedded HTTP backend settings. Defaults follow best practices:
    /// running with bearer-token auth and 60 req/min rate limit.</summary>
    [JsonPropertyName("api")]
    public ApiSettings Api { get; set; } = new();

    /// <summary>Clamps numeric fields and ensures the API token exists.</summary>
    public void Normalise()
    {
        if (Port < MinPort || Port > MaxPort) Port = DefaultPort;
        if (RefreshSeconds < MinRefreshSeconds) RefreshSeconds = MinRefreshSeconds;
        if (RefreshSeconds > MaxRefreshSeconds) RefreshSeconds = MaxRefreshSeconds;
        EnabledProviders ??= new List<string>();
        Api ??= new ApiSettings();
        Api.Normalise();
    }

    public AppConfig Clone() => new()
    {
        Port = Port,
        RefreshSeconds = RefreshSeconds,
        AlwaysOnTop = AlwaysOnTop,
        StickyMode = StickyMode,
        SoundEnabled = SoundEnabled,
        ToastEnabled = ToastEnabled,
        StartWithWindows = StartWithWindows,
        WebhookUrl = WebhookUrl,
        WebhookEnabled = WebhookEnabled,
        Language = Language,
        EnabledProviders = new List<string>(EnabledProviders),
        ImportedHistoryProviders = new List<string>(ImportedHistoryProviders),
        ProviderFirstSeen = new Dictionary<string, DateTimeOffset>(ProviderFirstSeen),
        Api = Api.Clone(),
    };
}

/// <summary>Per-endpoint configuration of the embedded HTTP backend.</summary>
public sealed class ApiSettings
{
    public const int MaxRateLimit = 6000; // 100 req/sec hard ceiling

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("require_token")]
    public bool RequireToken { get; set; } = true;

    [JsonPropertyName("token")]
    public string Token { get; set; } = "";

    [JsonPropertyName("rate_limit_enabled")]
    public bool RateLimitEnabled { get; set; } = true;

    [JsonPropertyName("rate_limit_per_minute")]
    public int RateLimitPerMinute { get; set; } = AppConfig.DefaultRateLimitPerMinute;

    /// <summary>
    /// Optional. When non-empty, only these IPs (exact match, e.g.
    /// "127.0.0.1") may call the API. Defaults to empty (allow all).
    /// </summary>
    [JsonPropertyName("ip_whitelist")]
    public List<string> IpWhitelist { get; set; } = new();

    /// <summary>
    /// IPs blocked at the network layer. Evaluated after the whitelist.
    /// </summary>
    [JsonPropertyName("ip_blacklist")]
    public List<string> IpBlacklist { get; set; } = new();

    public void Normalise()
    {
        if (RateLimitPerMinute < 1) RateLimitPerMinute = AppConfig.DefaultRateLimitPerMinute;
        if (RateLimitPerMinute > MaxRateLimit) RateLimitPerMinute = MaxRateLimit;
        if (string.IsNullOrWhiteSpace(Token)) Token = GenerateToken();
        IpWhitelist ??= new List<string>();
        IpBlacklist ??= new List<string>();
    }

    public ApiSettings Clone() => new()
    {
        Enabled = Enabled,
        RequireToken = RequireToken,
        Token = Token,
        RateLimitEnabled = RateLimitEnabled,
        RateLimitPerMinute = RateLimitPerMinute,
        IpWhitelist = new List<string>(IpWhitelist),
        IpBlacklist = new List<string>(IpBlacklist),
    };

    /// <summary>Generates a fresh 32-byte URL-safe random token.</summary>
    public static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}
