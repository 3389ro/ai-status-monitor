using System.Media;
using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>
/// Plays the Windows asterisk system sound whenever a provider transitions
/// from Operational to a non-operational state. Honours the per-user mute
/// flag from <see cref="ConfigStore"/> and rate-limits to avoid double-pings
/// when several providers fail simultaneously.
/// </summary>
public sealed class Notifier
{
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(2);

    private readonly ConfigStore _config;
    private readonly object _gate = new();
    private DateTimeOffset _lastPlayed = DateTimeOffset.MinValue;

    public Notifier(ConfigStore config) => _config = config;

    public void OnDowngrade(ProviderStatus previous, ProviderStatus next)
    {
        if (!_config.Get().SoundEnabled) return;
        lock (_gate)
        {
            if (DateTimeOffset.UtcNow - _lastPlayed < MinInterval) return;
            _lastPlayed = DateTimeOffset.UtcNow;
        }
        // Play on a background task so the fetcher loop is never blocked.
        Task.Run(() => SystemSounds.Asterisk.Play());
    }
}
