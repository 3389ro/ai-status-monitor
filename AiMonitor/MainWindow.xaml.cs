using System.Reflection;
using System.Windows;
using AiMonitor.ViewModels;

namespace AiMonitor;

public partial class MainWindow : Window
{
    public MainViewModel Vm { get; }

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        Vm = vm;
        DataContext = vm;
        vm.AlwaysOnTopChanged += (_, value) => Topmost = value;
        Topmost = vm.AlwaysOnTop;

        // Show the current assembly version next to the brand name in the
        // title bar (also shows in the Windows taskbar tooltip).
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        if (ver is not null) Title = $"AI Status Monitor — v{ver}";
    }
}
