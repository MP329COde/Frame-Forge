using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using FrameForge.Desktop.Design;
using FrameForge.Desktop.ViewModels;
using System.ComponentModel;

namespace FrameForge.Desktop;

public partial class MainWindow : Window
{
    private const double SidebarCollapseWidth = 1100;

    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainWindowViewModel viewModel) : this()
    {
        DataContext = viewModel;
        viewModel.PropertyChanged += HandleViewModelPropertyChanged;
        ApplyTheme(viewModel.SelectedTheme);
        viewModel.IsSidebarExpanded = Bounds.Width >= SidebarCollapseWidth;
    }

    private void HandleSizeChanged(object? sender, SizeChangedEventArgs eventArgs)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.IsSidebarExpanded = eventArgs.NewSize.Width >= SidebarCollapseWidth;
        }
    }

    private void HandleGlobalSearchKeyDown(object? sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Enter && DataContext is MainWindowViewModel viewModel)
        {
            viewModel.NavigateToCatalogCommand.Execute(null);
            eventArgs.Handled = true;
        }
    }

    private void HandleViewModelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.SelectedTheme)
            && DataContext is MainWindowViewModel viewModel)
        {
            ApplyTheme(viewModel.SelectedTheme);
        }
    }

    private static void ApplyTheme(string themeName)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        application.RequestedThemeVariant = themeName switch
        {
            "Sombre" => ThemeVariant.Dark,
            "Clair" => ThemeVariant.Light,
            "Contraste élevé" => FrameForgeThemeVariants.HighContrast,
            _ => ThemeVariant.Default
        };
    }
}
