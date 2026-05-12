using System.Windows;

namespace AiMonitor.Theme;

/// <summary>Two available themes for the application.</summary>
public enum ThemeKind
{
    Light,
    Dark,
}

/// <summary>
/// Swaps the resource dictionary that defines colour tokens at runtime so
/// any element bound via <c>DynamicResource</c> repaints immediately.
/// </summary>
public static class ThemeManager
{
    private const string LightUri = "pack://application:,,,/Theme/Tokens.Light.xaml";
    private const string DarkUri = "pack://application:,,,/Theme/Tokens.Dark.xaml";

    public static ThemeKind Current { get; private set; } = ThemeKind.Light;

    public static event EventHandler<ThemeKind>? ThemeChanged;

    public static void Apply(ThemeKind kind)
    {
        var resources = Application.Current?.Resources;
        if (resources is null) return;

        var uri = kind == ThemeKind.Dark ? DarkUri : LightUri;
        var dict = new ResourceDictionary { Source = new Uri(uri, UriKind.Absolute) };

        // Replace any previously-registered tokens dictionary (the entries
        // whose key shape matches) with the new one. We identify the tokens
        // dictionary by the presence of "BgBrush" which only exists there.
        var merged = resources.MergedDictionaries;
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i].Contains("BgBrush"))
                merged.RemoveAt(i);
        }
        merged.Insert(0, dict);

        Current = kind;
        ThemeChanged?.Invoke(null, kind);
    }
}
