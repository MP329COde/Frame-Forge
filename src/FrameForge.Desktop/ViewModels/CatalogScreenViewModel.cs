namespace FrameForge.Desktop.ViewModels;

public sealed class CatalogScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsCatalogPage;
}
