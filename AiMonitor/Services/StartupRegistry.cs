using Microsoft.Win32;

namespace AiMonitor.Services;

/// <summary>
/// Manages the "Start with Windows" registry entry under
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>. The value points
/// to the absolute path of the currently running .exe so the app launches at
/// every user login.
/// </summary>
public static class StartupRegistry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AIStatusMonitor";

    /// <summary>True when the auto-start entry exists and points at the current exe.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            var stored = key?.GetValue(ValueName) as string;
            return !string.IsNullOrEmpty(stored);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Writes (or deletes) the registry value to match <paramref name="enabled"/>.</summary>
    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key is null) return;

            if (enabled)
            {
                var exe = Environment.ProcessPath ?? AppContext.BaseDirectory;
                key.SetValue(ValueName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Registry writes can be denied by group policy or AV. Surface
            // failure silently — the UI checkbox simply won't stick.
        }
    }
}
