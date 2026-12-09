using System.ComponentModel;
using System.Windows.Input;

namespace FrameForge.Desktop.ViewModels;

public sealed class HomeScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    public override bool IsActive => Shell.IsHomePage;

    public DescriptionScreenViewModel DescriptionScreen => Shell.DescriptionScreen;

    public ProjectsScreenViewModel ProjectsScreen => Shell.ProjectsScreen;

    public IReadOnlyList<FrameworkCardViewModel> AvailableTemplates => Shell.AvailableTemplates;

    public string FrameworkCount => Shell.FrameworkCount;

    public int FavoriteCount => Shell.FavoriteCount;

    public int GenerationTemplateCount => Shell.GenerationTemplateCount;

    public bool HasCatalogError => Shell.HasCatalogError;

    public string? CatalogError => Shell.CatalogError;

    public ICommand UseFrameworkForProjectCommand => Shell.UseFrameworkForProjectCommand;

    public ICommand NavigateToDescriptionCommand => Shell.NavigateToDescriptionCommand;

    public ICommand NavigateToCatalogCommand => Shell.NavigateToCatalogCommand;

    public ICommand NavigateToNewProjectCommand => Shell.NavigateToNewProjectCommand;

    public ICommand NavigateToProjectsCommand => Shell.NavigateToProjectsCommand;

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.FavoriteCount))
        {
            OnPropertyChanged(nameof(FavoriteCount));
        }
    }
}
