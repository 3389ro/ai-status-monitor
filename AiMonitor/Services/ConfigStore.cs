using System.IO;
using System.Text.Json;
using AiMonitor.Models;

namespace AiMonitor.Services;

/// <summary>
/// Loads and persists the local JSON configuration. Concurrent access from
/// the UI and the HTTP API is serialised by an internal lock.
/// </summary>
public sealed class ConfigStore
{
    public const string AppFolderName = "AIStatusMonitor";
    public const string ConfigFileName = "config.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly object _gate = new();
    private readonly string _path;
    private AppConfig _current;

    public event EventHandler<AppConfig>? Changed;

    private ConfigStore(string path, AppConfig initial)
    {
        _path = path;
        _current = initial;
    }

    /// <summary>Returns the absolute path of <c>config.json</c>.</summary>
    public static string ResolvePath()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            AppFolderName);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, ConfigFileName);
    }

    /// <summary>
    /// Loads the configuration from disk, creating a default file on first
    /// run. A corrupt file falls back to defaults rather than failing.
    /// </summary>
    public static ConfigStore Load()
    {
        var path = ResolvePath();
        AppConfig cfg;
        if (File.Exists(path))
        {
            try
            {
                cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path))
                      ?? new AppConfig();
            }
            catch
            {
                cfg = new AppConfig();
            }
        }
        else
        {
            cfg = new AppConfig();
        }
        cfg.Normalise();
        var store = new ConfigStore(path, cfg);
        store.PersistUnsafe();
        return store;
    }

    public AppConfig Get()
    {
        lock (_gate) return _current.Clone();
    }

    /// <summary>Applies a full configuration update and persists it.</summary>
    public AppConfig Update(AppConfig next)
    {
        next.Normalise();
        lock (_gate)
        {
            _current = next.Clone();
            PersistUnsafe();
        }
        Changed?.Invoke(this, next.Clone());
        return next.Clone();
    }

    /// <summary>
    /// Records the timestamp of the first successful observation for a
    /// provider, used as the lower bound of "actual data we have" by the
    /// uptime calculator. Idempotent — only writes the first time per
    /// provider.
    /// </summary>
    public void RecordFirstSeen(string providerId, DateTimeOffset at)
    {
        if (string.IsNullOrEmpty(providerId)) return;
        bool changed;
        lock (_gate)
        {
            if (_current.ProviderFirstSeen.ContainsKey(providerId)) return;
            _current.ProviderFirstSeen[providerId] = at;
            changed = true;
            PersistUnsafe();
        }
        if (changed) Changed?.Invoke(this, _current.Clone());
    }

    /// <summary>Replaces only the list of enabled provider IDs.</summary>
    public AppConfig SetEnabledProviders(IEnumerable<string> ids)
    {
        var clean = ids
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct()
            .ToList();
        lock (_gate)
        {
            _current.EnabledProviders = clean;
            PersistUnsafe();
        }
        var snapshot = Get();
        Changed?.Invoke(this, snapshot);
        return snapshot;
    }

    private void PersistUnsafe()
    {
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_current, JsonOptions));
        if (File.Exists(_path)) File.Delete(_path);
        File.Move(tmp, _path);
    }
}
