using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Converts a raw response from an official provider status endpoint into the
/// normalised <see cref="ProviderStatus"/> model. Implementations must never
/// throw on malformed input — they classify failures as
/// <see cref="Status.Unknown"/> via <see cref="ProviderStatus.Unknown"/>.
/// </summary>
public interface IProviderParser
{
    ProviderStatus Parse(Provider provider, string payload);
}

public static class ParserFactory
{
    public static IProviderParser For(ParserKind kind) => kind switch
    {
        ParserKind.Statuspage => new StatuspageParser(),
        ParserKind.GoogleCloud => new GoogleCloudParser(),
        ParserKind.Azure => new AzureParser(),
        ParserKind.XaiRss => new XaiRssParser(),
        ParserKind.Instatus => new InstatusParser(),
        ParserKind.BetterStack => new BetterStackParser(),
        ParserKind.Unsupported => new UnsupportedParser(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
