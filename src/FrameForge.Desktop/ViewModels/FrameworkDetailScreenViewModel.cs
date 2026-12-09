using System.ComponentModel;

namespace FrameForge.Desktop.ViewModels;

public sealed class FrameworkDetailScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsDetailPage;

    public bool IsSelectedFrameworkFavorite => Shell.SelectedFramework?.IsFavorite ?? false;

    public string SelectedFrameworkName => Shell.SelectedFramework?.Framework.Name ?? string.Empty;

    public string SelectedFrameworkCategory =>
        Shell.SelectedFramework is null
            ? string.Empty
            : $"{Shell.SelectedFramework.Framework.Language} · {Shell.SelectedFramework.Framework.Category}";

    public string SelectedFrameworkDescription => Shell.SelectedFramework?.Framework.Description ?? string.Empty;

    public IReadOnlyList<string> SelectedFrameworkUseCases =>
        Shell.SelectedFramework?.Framework.UseCases ?? Array.Empty<string>();

    public IReadOnlyList<string> SelectedFrameworkStrengths =>
        Shell.SelectedFramework?.Framework.Strengths ?? Array.Empty<string>();

    public IReadOnlyList<string> SelectedFrameworkLimitations =>
        Shell.SelectedFramework?.Framework.Limitations ?? Array.Empty<string>();

    public bool HasSelectedFrameworkUseCases => SelectedFrameworkUseCases.Count > 0;

    public bool HasSelectedFrameworkStrengths => SelectedFrameworkStrengths.Count > 0;

    public bool HasSelectedFrameworkLimitations => SelectedFrameworkLimitations.Count > 0;

    public string SelectedFrameworkSupportLabel => Shell.SelectedFramework?.SupportLabel ?? string.Empty;

    public string SelectedFrameworkSupportDescription => Shell.SelectedFramework?.SupportDescription ?? string.Empty;

    public string SelectedFrameworkCreationCommand => Shell.SelectedFramework?.Framework.CreationCommand ?? string.Empty;

    public bool HasSelectedFrameworkFrameForgeCommand => Shell.SelectedFramework?.CanCreate ?? false;

    public string SelectedFrameworkFrameForgeCommand =>
        Shell.SelectedFramework is { CanCreate: true } framework
            ? $"frameforge new MonProjet --template {framework.Framework.Id} --dir ."
            : string.Empty;

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.SelectedFramework))
        {
            OnPropertyChanged(nameof(IsSelectedFrameworkFavorite));
            OnPropertyChanged(nameof(SelectedFrameworkName));
            OnPropertyChanged(nameof(SelectedFrameworkCategory));
            OnPropertyChanged(nameof(SelectedFrameworkDescription));
            OnPropertyChanged(nameof(SelectedFrameworkUseCases));
            OnPropertyChanged(nameof(SelectedFrameworkStrengths));
            OnPropertyChanged(nameof(SelectedFrameworkLimitations));
            OnPropertyChanged(nameof(HasSelectedFrameworkUseCases));
            OnPropertyChanged(nameof(HasSelectedFrameworkStrengths));
            OnPropertyChanged(nameof(HasSelectedFrameworkLimitations));
            OnPropertyChanged(nameof(SelectedFrameworkSupportLabel));
            OnPropertyChanged(nameof(SelectedFrameworkSupportDescription));
            OnPropertyChanged(nameof(SelectedFrameworkCreationCommand));
            OnPropertyChanged(nameof(HasSelectedFrameworkFrameForgeCommand));
            OnPropertyChanged(nameof(SelectedFrameworkFrameForgeCommand));
        }
    }
}
