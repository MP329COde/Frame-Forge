using CommunityToolkit.Mvvm.ComponentModel;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class ProjectVariableViewModel(string name, string description) : ObservableObject
{
    public string Name { get; } = name;

    public string Description { get; } = description;

    [ObservableProperty]
    private string value = string.Empty;
}
