using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AiMonitor.Api;
using AiMonitor.Models;
using AiMonitor.Services;

namespace AiMonitor.ViewModels;

/// <summary>
/// Backs the API Configuration window. Mirrors every field of
/// <see cref="ApiSettings"/> as a two-way bindable property and exposes
/// Start/Stop/Regenerate/Save commands.
/// </summary>
public sealed partial class ApiConfigViewModel : ObservableObject
{
    private readonly ConfigStore _config;
    private readonly ApiServer _server;

    [ObservableProperty] private bool _serverRunning;
    [ObservableProperty] private string _serverStateLabel = "Stopped";
    [ObservableProperty] private string _baseUrl = "";
    [ObservableProperty] private string _docsUrl = "";

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private bool _requireToken;
    [ObservableProperty] private string _token = "";
    [ObservableProperty] private bool _rateLimitEnabled;
    [ObservableProperty] private int _rateLimitPerMinute;
    [ObservableProperty] private string _ipWhitelistText = "";
    [ObservableProperty] private string _ipBlacklistText = "";

    [ObservableProperty] private string _statusMessage = "";

    public ApiConfigViewModel(ConfigStore config, ApiServer server)
    {
        _config = config;
        _server = server;

        LoadFromConfig();
        RefreshServerState();

        _server.StateChanged += (_, _) => RefreshServerState();
    }

    private void LoadFromConfig()
    {
        var cfg = _config.Get();
        Enabled = cfg.Api.Enabled;
        RequireToken = cfg.Api.RequireToken;
        Token = cfg.Api.Token;
        RateLimitEnabled = cfg.Api.RateLimitEnabled;
        RateLimitPerMinute = cfg.Api.RateLimitPerMinute;
        IpWhitelistText = string.Join(Environment.NewLine, cfg.Api.IpWhitelist);
        IpBlacklistText = string.Join(Environment.NewLine, cfg.Api.IpBlacklist);
        BaseUrl = $"http://127.0.0.1:{cfg.Port}";
        DocsUrl = $"{BaseUrl}/docs";
    }

    private void RefreshServerState()
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            ServerRunning = _server.IsRunning;
            ServerStateLabel = _server.IsRunning ? "Running" : "Stopped";
        });
    }

    [RelayCommand]
    private async Task StartServer()
    {
        _server.Start();
        StatusMessage = _server.IsRunning ? "API server started." : "API server is disabled in configuration — toggle 'API enabled' and Save first.";
        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task StopServer()
    {
        await _server.StopAsync();
        StatusMessage = "API server stopped.";
    }

    [RelayCommand]
    private void RegenerateToken()
    {
        Token = ApiSettings.GenerateToken();
        StatusMessage = "New token generated — click Save to apply.";
    }

    [RelayCommand]
    private void CopyToken()
    {
        if (string.IsNullOrEmpty(Token)) return;
        try
        {
            Clipboard.SetText(Token);
            StatusMessage = "Token copied to clipboard.";
        }
        catch
        {
            StatusMessage = "Could not access clipboard.";
        }
    }

    [RelayCommand]
    private void OpenDocs()
    {
        if (!_server.IsRunning)
        {
            StatusMessage = "Start the API server before opening the docs.";
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = DocsUrl, UseShellExecute = true });
        }
        catch
        {
            StatusMessage = "Could not open the default browser.";
        }
    }

    [RelayCommand]
    private async Task Save()
    {
        var current = _config.Get();
        current.Api.Enabled = Enabled;
        current.Api.RequireToken = RequireToken;
        current.Api.Token = string.IsNullOrWhiteSpace(Token) ? ApiSettings.GenerateToken() : Token.Trim();
        current.Api.RateLimitEnabled = RateLimitEnabled;
        current.Api.RateLimitPerMinute = RateLimitPerMinute;
        current.Api.IpWhitelist = ParseIpList(IpWhitelistText);
        current.Api.IpBlacklist = ParseIpList(IpBlacklistText);
        var applied = _config.Update(current);

        // Reflect any clamping applied by the store.
        Token = applied.Api.Token;
        RateLimitPerMinute = applied.Api.RateLimitPerMinute;

        await _server.ApplyConfigAsync();
        StatusMessage = "Saved. API is now " + (_server.IsRunning ? "running" : "stopped") + ".";
    }

    private static List<string> ParseIpList(string text) =>
        text.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .Distinct()
            .ToList();
}
