using System.Diagnostics;
using System.Reflection;
using System.Windows;

namespace AiMonitor;

public partial class AboutWindow : Window
{
    /// <summary>Public site of the AI Status Monitor publisher.</summary>
    private const string PublisherSiteUrl = "https://3389.ro";

    /// <summary>Direct anchor to the contact form on the publisher site.</summary>
    private const string PublisherContactUrl = "https://3389.ro/#contact";

    public AboutWindow()
    {
        InitializeComponent();
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = ver?.ToString() ?? "1.0.0.0";
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnVisitSiteClick(object sender, RoutedEventArgs e) =>
        OpenBrowser(PublisherSiteUrl);

    private void OnContactClick(object sender, RoutedEventArgs e) =>
        OpenBrowser(PublisherContactUrl);

    /// <summary>
    /// Opens an external URL via the user's default browser. Falls back
    /// silently when the system cannot launch a browser.
    /// </summary>
    private static void OpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // Best-effort: never crash the About dialog on browser failure.
        }
    }
}
