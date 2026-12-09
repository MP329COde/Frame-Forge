namespace FrameForge.Desktop.ViewModels;

public sealed class ProjectsScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsProjectsPage;
}
