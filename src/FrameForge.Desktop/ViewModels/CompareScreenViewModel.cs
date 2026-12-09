namespace FrameForge.Desktop.ViewModels;

public sealed class CompareScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsComparePage;
}
