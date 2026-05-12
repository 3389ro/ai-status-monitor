using System.IO;
using System.Text.Json;
using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>Bounded JSON log of status transitions persisted under %APPDATA%.</summary>
public sealed class HistoryLog
{
    public const int MaxEntries = 500;
    public const string FileName = "history.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly object _gate = new();
    private readonly string _path;
    private readonly List<HistoryEvent> _entries;

    private HistoryLog(string path, List<HistoryEvent> entries)
    {
        _path = path;
        _entries = entries;
    }

    public static HistoryLog Open()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            ConfigStore.AppFolderName);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, FileName);

        List<HistoryEvent> entries;
        if (File.Exists(path))
        {
            try
            {
                entries = JsonSerializer.Deserialize<List<HistoryEvent>>(File.ReadAllText(path))
                          ?? new List<HistoryEvent>();
            }
            catch
            {
                entries = new List<HistoryEvent>();
            }
        }
        else
        {
            entries = new List<HistoryEvent>();
        }
        return new HistoryLog(path, entries);
    }

    /// <summary>Returns a snapshot of every retained event, most-recent first.</summary>
    public IReadOnlyList<HistoryEvent> All()
    {
        lock (_gate)
        {
            return _entries.AsEnumerable().Reverse().ToList();
        }
    }

    /// <summary>
    /// Bulk-appends imported historical events (e.g. back-filled from a
    /// provider API at startup). Order is not significant — callers should
    /// not rely on the list being sorted on disk; consumers sort by
    /// <see cref="HistoryEvent.At"/> when needed.
    /// </summary>
    public void ImportEvents(IEnumerable<HistoryEvent> events)
    {
        List<HistoryEvent> snapshot;
        lock (_gate)
        {
            foreach (var e in events) _entries.Add(e);
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }
            snapshot = new List<HistoryEvent>(_entries);
        }
        Task.Run(() => Persist(snapshot));
    }

    public void RecordTransition(ProviderStatus previous, ProviderStatus next)
    {
        var evt = new HistoryEvent
        {
            At = DateTimeOffset.UtcNow,
            ProviderId = next.ProviderId,
            ProviderName = next.ProviderName,
            PreviousStatus = previous.Status.Label(),
            NewStatus = next.Status.Label(),
            IncidentTitle = next.IncidentTitle,
            MaintenanceTitle = next.MaintenanceTitle,
            Description = next.Description,
            SourceUrl = next.SourceUrl,
        };

        List<HistoryEvent> snapshot;
        lock (_gate)
        {
            _entries.Add(evt);
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }
            snapshot = new List<HistoryEvent>(_entries);
        }

        // History is best-effort; persist asynchronously so a slow disk does
        // not stall the fetcher.
        Task.Run(() => Persist(snapshot));
    }

    private void Persist(List<HistoryEvent> entries)
    {
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(entries, JsonOptions));
            if (File.Exists(_path)) File.Delete(_path);
            File.Move(tmp, _path);
        }
        catch
        {
            // Swallow: history persistence must never crash the app.
        }
    }
}
