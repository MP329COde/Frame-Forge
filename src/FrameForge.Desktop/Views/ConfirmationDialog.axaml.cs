using Avalonia.Controls;
using Avalonia.Interactivity;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Views;

public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog()
    {
        InitializeComponent();
        Opened += (_, _) => CancelButton.Focus();
    }

    public ConfirmationDialog(ConfirmationRequest request) : this()
    {
        DataContext = request;
    }

    private void HandleCancel(object? sender, RoutedEventArgs eventArgs) => Close(false);

    private void HandleConfirm(object? sender, RoutedEventArgs eventArgs) => Close(true);
}
