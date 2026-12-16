using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class FrameworkPreviewPanelViewModel(MainWindowViewModel shell) : ObservableObject
{
    private FrameworkCardViewModel? selectedFramework;

    public FrameworkCardViewModel? SelectedFramework
    {
        get => selectedFramework;
        private set
        {
            if (SetProperty(ref selectedFramework, value))
            {
                OnPropertyChanged(nameof(IsOpen));
                OnPropertyChanged(nameof(FrameworkName));
                OnPropertyChanged(nameof(FrameworkCategory));
                OnPropertyChanged(nameof(FrameworkDescription));
                OnPropertyChanged(nameof(SupportLabel));
                OnPropertyChanged(nameof(SupportDescription));
                OnPropertyChanged(nameof(CanCreateProject));
                OnPropertyChanged(nameof(UseCases));
                OnPropertyChanged(nameof(Strengths));
                OnPropertyChanged(nameof(Limitations));
                OnPropertyChanged(nameof(Prerequisites));
                OnPropertyChanged(nameof(HasUseCases));
                OnPropertyChanged(nameof(HasStrengths));
                OnPropertyChanged(nameof(HasLimitations));
                OnPropertyChanged(nameof(HasPrerequisites));
            }
        }
    }

    public bool IsOpen => SelectedFramework is not null;

    public string FrameworkName => SelectedFramework?.Framework.Name ?? string.Empty;

    public string FrameworkCategory => SelectedFramework is null
        ? string.Empty
        : $"{SelectedFramework.Framework.Language} · {SelectedFramework.Framework.Category}";

    public string FrameworkDescription => SelectedFramework?.Framework.Description ?? string.Empty;

    public string SupportLabel => SelectedFramework?.SupportLabel ?? string.Empty;

    public string SupportDescription => SelectedFramework?.SupportDescription ?? string.Empty;

    public bool CanCreateProject => SelectedFramework?.CanCreate == true;

    public IReadOnlyList<string> UseCases => SelectedFramework?.Framework.UseCases ?? Array.Empty<string>();

    public IReadOnlyList<string> Strengths => SelectedFramework?.Framework.Strengths ?? Array.Empty<string>();

    public IReadOnlyList<string> Limitations => SelectedFramework?.Framework.Limitations ?? Array.Empty<string>();

    public IReadOnlyList<string> Prerequisites => SelectedFramework?.Framework.Prerequisites ?? Array.Empty<string>();

    public bool HasUseCases => UseCases.Count > 0;

    public bool HasStrengths => Strengths.Count > 0;

    public bool HasLimitations => Limitations.Count > 0;

    public bool HasPrerequisites => Prerequisites.Count > 0;

    public void Show(FrameworkCardViewModel? framework)
    {
        SelectedFramework = framework;
    }

    public void Dismiss()
    {
        SelectedFramework = null;
    }

    [RelayCommand]
    private void ClosePreview() => Dismiss();

    [RelayCommand]
    private void OpenDetails()
    {
        if (SelectedFramework is { } framework)
        {
            Dismiss();
            shell.OpenFrameworkDetailsCommand.Execute(framework);
        }
    }

    [RelayCommand]
    private void CreateProject()
    {
        if (SelectedFramework is { CanCreate: true } framework)
        {
            Dismiss();
            shell.UseFrameworkForProjectCommand.Execute(framework.Framework.Id);
        }
    }
}
