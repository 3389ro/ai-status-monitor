using System.IO;
using System.Text.Json;
using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>
/// Persistent store of <see cref="IncidentInterval"/> entries. Backed by a
/// single JSON file under <c>%APPDATA%\AIStatusMonitor\incidents.json</c>.
/// Deduplicates by (ProviderId, IncidentId) on insert/update.
/// </summary>
public sealed class IncidentLog
{
    public const string FileName = "incidents.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly object _gate = new();
    private readonly string _path;
    private readonly Dictionary<string, IncidentInterval> _byKey;

    private IncidentLog(string path, Dictionary<string, IncidentInterval> byKey)
    {
        _path = path;
        _byKey = byKey;
    }

    public static IncidentLog Open()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            ConfigStore.AppFolderName);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, FileName);

        var dict = new Dictionary<string, IncidentInterval>();
        if (File.Exists(path))
        {
            try
            {
                var list = JsonSerializer.Deserialize<List<IncidentInterval>>(File.ReadAllText(path));
                if (list is not null)
                {
                    foreach (var i in list) dict[Key(i.ProviderId, i.IncidentId)] = i;
                }
            }
            catch { /* corrupt file → start empty */ }
        }
        return new IncidentLog(path, dict);
    }

    private static string Key(string providerId, string incidentId) =>
        providerId + "::" + incidentId;

    /// <summary>
    /// Inserts new intervals or updates an existing one with the same
    /// (ProviderId, IncidentId). Returns the number of new intervals added.
    /// </summary>
    public int Upsert(IEnumerable<IncidentInterval> intervals)
    {
        int added = 0;
        List<IncidentInterval> snapshot;
        lock (_gate)
        {
            foreach (var i in intervals)
            {
                var key = Key(i.ProviderId, i.IncidentId);
                if (!_byKey.ContainsKey(key)) added++;
                _byKey[key] = i;
            }
            snapshot = _byKey.Values.ToList();
        }
        Task.Run(() => Persist(snapshot));
        return added;
    }

    /// <summary>
    /// Returns intervals for one provider that overlap the supplied window.
    /// Open intervals (End == null) are treated as overlapping anything that
    /// starts before "now".
    /// </summary>
    public IReadOnlyList<IncidentInterval> InWindow(string providerId,
        DateTimeOffset windowStart, DateTimeOffset windowEnd)
    {
        lock (_gate)
        {
            return _byKey.Values
                .Where(i => i.ProviderId == providerId)
                .Where(i =>
                {
                    var effectiveEnd = i.End ?? windowEnd;
                    return effectiveEnd > windowStart && i.Start < windowEnd;
                })
                .ToList();
        }
    }

    /// <summary>
    /// Returns the most recent open (unresolved) live interval for a provider,
    /// or null when none exists. Used by the live-transition tracker to close
    /// an interval when the provider returns to Operational.
    /// </summary>
    public IncidentInterval? LatestOpenLive(string providerId)
    {
        lock (_gate)
        {
            return _byKey.Values
                .Where(i => i.ProviderId == providerId && i.Source == "live" && i.End is null)
                .OrderByDescending(i => i.Start)
                .FirstOrDefault();
        }
    }

    /// <summary>Closes an existing open interval at the supplied timestamp.</summary>
    public void Close(IncidentInterval interval, DateTimeOffset endAt)
    {
        List<IncidentInterval> snapshot;
        lock (_gate)
        {
            interval.End = endAt;
            snapshot = _byKey.Values.ToList();
        }
        Task.Run(() => Persist(snapshot));
    }

    /// <summary>Returns every recorded interval, most-recent first.</summary>
    public IReadOnlyList<IncidentInterval> All()
    {
        lock (_gate)
        {
            return _byKey.Values.OrderByDescending(i => i.Start).ToList();
        }
    }

    private void Persist(List<IncidentInterval> entries)
    {
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(entries, JsonOptions));
            if (File.Exists(_path)) File.Delete(_path);
            File.Move(tmp, _path);
        }
        catch { /* best-effort */ }
    }
}
