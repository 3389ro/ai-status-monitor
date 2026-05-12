using System.Windows;
using AiMonitor.Api;
using AiMonitor.Models;
using AiMonitor.Services;
using AiMonitor.ViewModels;
using Hardcodet.Wpf.TaskbarNotification;

namespace AiMonitor;

public partial class App : Application
{
    private ConfigStore? _config;
    private ProviderRegistry? _registry;
    private HistoryLog? _history;
    private IncidentLog? _incidents;
    private Notifier? _notifier;
    private ToastNotifier? _toast;
    private WebhookSender? _webhook;
    private UptimeCalculator? _uptime;
    private HistoryImporter? _historyImporter;
    private StatusFetcher? _fetcher;
    private ApiServer? _api;
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;
    private StickyWindow? _stickyWindow;
    private TaskbarIcon? _tray;
    private TrayIconPainter? _trayPainter;
    private ApiConfigWindow? _apiConfigWindow;
    private SettingsWindow? _settingsWindow;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        _config = ConfigStore.Load();
        _registry = new ProviderRegistry();
        _history = HistoryLog.Open();
        _incidents = IncidentLog.Open();
        _notifier = new Notifier(_config);
        _toast = new ToastNotifier(_config);
        _webhook = new WebhookSender(_config);
        _uptime = new UptimeCalculator(_incidents, _config);
        _historyImporter = new HistoryImporter(_config, _registry, _incidents);
        _fetcher = new StatusFetcher(_config, _registry, _history, _incidents,
            _notifier, _webhook, _toast);
        _api = new ApiServer(_config, _registry, _fetcher, _history, _incidents, _uptime);

        // The data model changed in this version — wipe the legacy imported
        // flags so we re-import into the new IncidentLog on first run.
        if (_config.Get().ImportedHistoryProviders.Count > 0 &&
            _incidents.All().Count == 0)
        {
            var clean = _config.Get();
            clean.ImportedHistoryProviders.Clear();
            _config.Update(clean);
        }

        // Kick off historical incident import in the background. Once it
        // finishes we explicitly trigger a refresh so the UI repaints with
        // the freshly-imported intervals immediately, rather than waiting
        // for the next scheduled poll.
        _ = Task.Run(async () =>
        {
            try { await _historyImporter.ImportPendingAsync(); }
            catch { /* importer is already best-effort */ }
            _fetcher?.RefreshNow();
        });

        _viewModel = new MainViewModel(_config, _registry, _fetcher, _uptime);
        _viewModel.RequestShowSticky += (_, _) => ShowSticky();
        _viewModel.RequestShowDashboard += (_, _) => ShowDashboard();
        _viewModel.RequestShowApiConfig += (_, _) => ShowApiConfig();
        _viewModel.RequestShowSettings += (_, _) => ShowSettings();
        _viewModel.RequestShowAbout += (_, _) => ShowAbout();
        _viewModel.RequestToggleTheme += (_, _) =>
            _viewModel!.DarkModeEnabled = !_viewModel.DarkModeEnabled;

        _mainWindow = new MainWindow(_viewModel);
        _stickyWindow = new StickyWindow(_viewModel);

        // X on either window quits the application — the tray "Quit" menu
        // item is the explicit alternative when the process is hidden.
        _mainWindow.Closing += (_, _) => Shutdown();
        _stickyWindow.Closing += (_, _) => Shutdown();

        BuildTrayIcon();
        // Re-paint the tray icon on every snapshot so its colour reflects
        // the worst observed status across enabled providers.
        _fetcher.Refreshed += (_, snap) =>
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                if (_tray is null || _trayPainter is null) return;
                var worst = TrayIconPainter.WorstFrom(snap.Summary);
                _tray.IconSource = _trayPainter.For(worst);
                _tray.ToolTipText = $"AI Status Monitor — worst: {worst.Label()}";
            });
        };

        _fetcher.Start();
        _api.Start();

        if (_config.Get().StickyMode) ShowSticky();
        else ShowDashboard();
    }

    private void ShowDashboard()
    {
        if (_mainWindow is null) return;
        _stickyWindow?.Hide();
        _mainWindow.Show();
        _mainWindow.Activate();
    }

    private void ShowSticky()
    {
        if (_stickyWindow is null) return;
        _mainWindow?.Hide();
        _stickyWindow.Show();
        _stickyWindow.Activate();
    }

    private void ShowAbout()
    {
        var about = new AboutWindow { Owner = _mainWindow };
        about.ShowDialog();
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(_viewModel!)
            {
                Owner = _mainWindow,
            };
        }
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ShowApiConfig()
    {
        if (_apiConfigWindow is null)
        {
            var vm = new ApiConfigViewModel(_config!, _api!);
            _apiConfigWindow = new ApiConfigWindow(vm)
            {
                Owner = _mainWindow,
            };
            _apiConfigWindow.Closing += (_, args) =>
            {
                args.Cancel = true;
                _apiConfigWindow!.Hide();
            };
        }
        _apiConfigWindow.Show();
        _apiConfigWindow.Activate();
    }

    private void BuildTrayIcon()
    {
        _trayPainter = new TrayIconPainter();
        _tray = new TaskbarIcon
        {
            ToolTipText = "AI Status Monitor",
            IconSource = _trayPainter.For(Models.Status.Operational),
            ContextMenu = BuildTrayMenu(),
        };
        _tray.TrayLeftMouseDown += (_, _) => ShowDashboard();

        // Hook toast source so notifications come from the tray balloon.
        _toast?.AttachTo(_tray);
    }

    private System.Windows.Controls.ContextMenu BuildTrayMenu()
    {
        var menu = new System.Windows.Controls.ContextMenu();

        var dashboard = new System.Windows.Controls.MenuItem { Header = "Dashboard" };
        dashboard.Click += (_, _) => ShowDashboard();
        menu.Items.Add(dashboard);

        var sticky = new System.Windows.Controls.MenuItem { Header = "Sticky widget" };
        sticky.Click += (_, _) => ShowSticky();
        menu.Items.Add(sticky);

        var refresh = new System.Windows.Controls.MenuItem { Header = "Refresh now" };
        refresh.Click += (_, _) => _fetcher?.RefreshNow();
        menu.Items.Add(refresh);

        var settings = new System.Windows.Controls.MenuItem { Header = "Settings" };
        settings.Click += (_, _) => ShowSettings();
        menu.Items.Add(settings);

        var apiConfig = new System.Windows.Controls.MenuItem { Header = "API Configuration" };
        apiConfig.Click += (_, _) => ShowApiConfig();
        menu.Items.Add(apiConfig);

        menu.Items.Add(new System.Windows.Controls.Separator());

        var quit = new System.Windows.Controls.MenuItem { Header = "Quit" };
        quit.Click += (_, _) => Shutdown();
        menu.Items.Add(quit);

        return menu;
    }

    private async void OnExit(object sender, ExitEventArgs e)
    {
        _tray?.Dispose();
        _webhook?.Dispose();
        if (_api is not null) await _api.DisposeAsync();
        if (_fetcher is not null) await _fetcher.DisposeAsync();
    }
}
