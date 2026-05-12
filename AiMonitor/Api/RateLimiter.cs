namespace AiMonitor.Api;

/// <summary>
/// Sliding-window rate limiter keyed by client IP. The limiter is intentionally
/// tiny — it keeps a per-IP queue of timestamps and trims entries older than
/// 60 seconds on each call.
/// </summary>
public sealed class RateLimiter
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly object _gate = new();
    private readonly Dictionary<string, Queue<DateTimeOffset>> _buckets = new();

    /// <summary>
    /// Tries to allow a request from the given IP. Returns true when the call
    /// is below the per-minute limit; false when it should be rejected with
    /// HTTP 429.
    /// </summary>
    public bool TryAcquire(string ip, int limitPerMinute)
    {
        if (limitPerMinute <= 0) return true;
        var now = DateTimeOffset.UtcNow;
        var threshold = now - Window;

        lock (_gate)
        {
            if (!_buckets.TryGetValue(ip, out var queue))
            {
                queue = new Queue<DateTimeOffset>();
                _buckets[ip] = queue;
            }
            while (queue.Count > 0 && queue.Peek() < threshold) queue.Dequeue();
            if (queue.Count >= limitPerMinute) return false;
            queue.Enqueue(now);
            return true;
        }
    }

    /// <summary>Removes every recorded request (e.g. when settings change).</summary>
    public void Reset()
    {
        lock (_gate) _buckets.Clear();
    }
}
