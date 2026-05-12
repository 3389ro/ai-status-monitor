using System.Windows;
using AiMonitor.ViewModels;

namespace AiMonitor;

public partial class ApiConfigWindow : Window
{
    public ApiConfigWindow(ApiConfigViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
