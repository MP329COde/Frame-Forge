namespace FrameForge.Desktop.ViewModels;

public sealed class NewProjectScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsNewProjectPage;
}
