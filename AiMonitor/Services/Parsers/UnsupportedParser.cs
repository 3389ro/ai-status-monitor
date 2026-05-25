using AiMonitor.Models;

namespace AiMonitor.Services.Parsers;

/// <summary>
/// Placeholder parser for providers that publish no machine-readable status
/// endpoint — typically a custom JavaScript single-page app whose status data
/// is loaded by client-side JS from an undocumented/internal API that is not
/// reachable from a plain HTTP client (Mistral's Checkly page, Zhipu's Vue
/// app). The fetch is short-circuited in <see cref="StatusFetcher"/> so this
/// is only the factory safety-net; it always reports the provider as Unknown
/// rather than fabricating data.
/// </summary>
public sealed class UnsupportedParser : IProviderParser
{
    public const string Reason = "Provider publishes no machine-readable status endpoint";

    public ProviderStatus Parse(Provider provider, string payload) =>
        ProviderStatus.Unknown(provider, Reason);
}
