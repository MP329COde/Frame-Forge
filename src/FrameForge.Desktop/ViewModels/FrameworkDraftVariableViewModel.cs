using CommunityToolkit.Mvvm.ComponentModel;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class FrameworkDraftVariableViewModel : ObservableObject
{
    [ObservableProperty]
    private string value;

    public FrameworkDraftVariableViewModel(string name, string value)
    {
        Name = name;
        this.value = value;
    }

    public string Name { get; }
}
