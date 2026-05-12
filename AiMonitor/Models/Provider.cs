namespace AiMonitor.Models;

/// <summary>Identifies which parser implementation handles a provider.</summary>
public enum ParserKind
{
    Statuspage,
    GoogleCloud,
    Azure,
    XaiRss,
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
