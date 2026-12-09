namespace FrameForge.Desktop.ViewModels;

public sealed class DescriptionScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsDescriptionPage;
}
