using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace FrameForge.Desktop.ViewModels;

public abstract class ScreenViewModel : ObservableObject
{
    protected ScreenViewModel(MainWindowViewModel shell)
    {
        Shell = shell;
        shell.PropertyChanged += HandleShellPropertyChanged;
    }

    public MainWindowViewModel Shell { get; }

    public abstract bool IsActive { get; }

    private void HandleShellPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName is nameof(MainWindowViewModel.CurrentPage)
            or nameof(MainWindowViewModel.SelectedFramework))
        {
            OnPropertyChanged(nameof(IsActive));
        }

        OnShellPropertyChanged(eventArgs);
    }

    protected virtual void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
    }
}
