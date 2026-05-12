using CommunityToolkit.Mvvm.ComponentModel;

namespace AiMonitor.ViewModels;

/// <summary>Single check-box entry inside the settings panel.</summary>
public sealed partial class ProviderSettingViewModel : ObservableObject
{
    public string Id { get; }
    public string Name { get; }

    [ObservableProperty] private bool _enabled;

    public ProviderSettingViewModel(string id, string name, bool enabled)
    {
        Id = id;
        Name = name;
        _enabled = enabled;
    }
}
