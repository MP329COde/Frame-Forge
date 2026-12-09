namespace FrameForge.Desktop.ViewModels;

public sealed class FrameworkDetailScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsDetailPage;
}
