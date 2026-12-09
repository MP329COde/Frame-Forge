namespace FrameForge.Desktop.ViewModels;

public sealed class HomeScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsHomePage;
}
