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

    public string SelectedFrameworkSupportLabel => Shell.SelectedFramework?.SupportLabel ?? string.Empty;

    public string SelectedFrameworkSupportDescription => Shell.SelectedFramework?.SupportDescription ?? string.Empty;

    public string SelectedFrameworkCreationCommand => Shell.SelectedFramework?.Framework.CreationCommand ?? string.Empty;

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.SelectedFramework))
        {
            OnPropertyChanged(nameof(IsSelectedFrameworkFavorite));
            OnPropertyChanged(nameof(SelectedFrameworkName));
            OnPropertyChanged(nameof(SelectedFrameworkCategory));
            OnPropertyChanged(nameof(SelectedFrameworkDescription));
            OnPropertyChanged(nameof(SelectedFrameworkSupportLabel));
            OnPropertyChanged(nameof(SelectedFrameworkSupportDescription));
            OnPropertyChanged(nameof(SelectedFrameworkCreationCommand));
        }
    }
}
