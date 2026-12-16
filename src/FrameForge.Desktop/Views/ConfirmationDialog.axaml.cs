using Avalonia.Controls;
using Avalonia.Interactivity;
using FrameForge.Desktop.Design;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Views;

public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            CancelButton.Focus();
            if (Content is Control content)
            {
                Motion.Appear(content, durationKey: "DurationSlow", easingKey: "EaseEmphasized", offset: 12);
            }
        };
    }

    public ConfirmationDialog(ConfirmationRequest request) : this()
    {
        DataContext = request;
    }

    private void HandleCancel(object? sender, RoutedEventArgs eventArgs) => Close(false);

    private void HandleConfirm(object? sender, RoutedEventArgs eventArgs) => Close(true);
}
