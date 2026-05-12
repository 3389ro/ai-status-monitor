using System.Windows;
using System.Windows.Input;
using AiMonitor.ViewModels;

namespace AiMonitor;

public partial class StickyWindow : Window
{
    public StickyWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Loaded += OnLoaded;
    }

    /// <summary>
    /// On first display, position the widget in the top-right of the primary
    /// working area with a small margin. Once the user drags it, the position
    /// is left untouched.
    /// </summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        const double margin = 12;
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - margin;
        Top = area.Top + margin;
    }

    /// <summary>
    /// WPF natively supports starting a drag operation from a child element
    /// via <see cref="Window.DragMove"/>. No Win32 trickery required.
    /// </summary>
    private void OnDragHandleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) =>
        Application.Current.Shutdown();

    private void OnExpandClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.ShowDashboardCommand.Execute(null);
        }
    }
}
