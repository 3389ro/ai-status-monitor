namespace AiMonitor.Models;

/// <summary>Identifies which parser implementation handles a provider.</summary>
public enum ParserKind
{
    Statuspage,
    GoogleCloud,
    Azure,
    XaiRss,
    Instatus,
    BetterStack,
    /// <summary>
    /// Provider publishes no machine-readable status endpoint (custom JS
    /// single-page app with no JSON/RSS feed). The fetch is short-circuited
    /// in <see cref="Services.StatusFetcher"/> and reported as Unknown.
    /// </summary>
    Unsupported,
}

/// <summary>Catalogue entry for a single AI provider status source.</summary>
public sealed record Provider(
    string Id,
    string Name,
    string StatusUrl,
    string FetchUrl,
    ParserKind Parser,
    bool IsDefault = false,
    string ServiceTag = "");
