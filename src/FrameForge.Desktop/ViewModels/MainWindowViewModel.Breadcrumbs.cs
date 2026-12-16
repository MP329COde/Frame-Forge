using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

namespace FrameForge.Desktop.ViewModels;

/// <summary>Segment du fil d'Ariane. Un segment sans commande n'est pas cliquable.</summary>
public sealed record BreadcrumbViewModel(string Label, ICommand? Command, bool IsFirst, bool IsCurrent)
{
    public bool IsLink => Command is not null;

    public bool IsText => Command is null;

    public string AutomationName => IsCurrent ? $"Page actuelle : {Label}" : IsLink ? $"Aller à {Label}" : Label;
}

public partial class MainWindowViewModel
{
    public ObservableCollection<BreadcrumbViewModel> Breadcrumbs { get; } = [];

    private void StartTrackingBreadcrumbs()
    {
        DocumentationScreen.PropertyChanged += HandleBreadcrumbSourceChanged;
        SettingsScreen.PropertyChanged += HandleBreadcrumbSourceChanged;
        RefreshBreadcrumbs();
    }

    private void HandleBreadcrumbSourceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(DocumentationScreenViewModel.DisplayContent)
            or nameof(SettingsScreenViewModel.SelectedSection))
        {
            RefreshBreadcrumbs();
        }
    }

    private void RefreshBreadcrumbs()
    {
        var trail = CreateTrail();
        var segments = trail.Select((segment, index) => new BreadcrumbViewModel(
            segment.Label,
            index == trail.Count - 1 ? null : segment.Command,
            index == 0,
            index == trail.Count - 1)).ToArray();
        if (segments.Select(Signature).SequenceEqual(Breadcrumbs.Select(Signature)))
        {
            return;
        }

        Breadcrumbs.Clear();
        foreach (var segment in segments)
        {
            Breadcrumbs.Add(segment);
        }

        static (string, bool) Signature(BreadcrumbViewModel segment) => (segment.Label, segment.IsCurrent);
    }

    private List<(string Label, ICommand? Command)> CreateTrail()
    {
        (string, ICommand?) work = ("Travailler", NavigateHomeCommand);
        (string, ICommand?) workstation = ("Mon poste", IsSetupPage ? null : NavigateToSetupCommand);
        (string, ICommand?) projects = (ProjectsPage, NavigateToProjectsCommand);
        (string, ICommand?) catalogRoot = (CatalogPage, NavigateToCatalogCommand);
        (string, ICommand?) newProject = (NewProjectPage, NavigateToNewProjectCommand);
        (string, ICommand?) setup = (SetupWizardViewModel.PageName, NavigateToSetupCommand);
        (string, ICommand?) current = (CurrentPage, null);

        return CurrentPage switch
        {
            HomePage or TerminalPage or ActivityPage => [current],
            ProjectsPage or CatalogPage or NewProjectPage => [work, current],
            TemplatesPage => [work, projects, current],
            DetailPage => [work, catalogRoot, (SelectedFramework?.Framework.Name ?? DetailPage, null)],
            ComparePage => [work, catalogRoot, current],
            DescriptionPage or FrameworkDraftPage => [work, newProject, current],
            ToolsPage or DiagnosticsPage => [workstation, setup, current],
            DocumentationPage => CreateDocumentationTrail(),
            SettingsPage =>
            [
                (SettingsPage, new RelayCommand(() => SettingsScreen.SelectedSection = SettingsScreenViewModel.SectionChoices[0])),
                (SettingsScreen.SelectedSection, null)
            ],
            _ => [workstation, current]
        };
    }

    private List<(string Label, ICommand? Command)> CreateDocumentationTrail()
    {
        List<(string Label, ICommand? Command)> trail =
        [
            (DocumentationPage, new RelayCommand(
                () => DocumentationScreen.OpenTopic(DocumentationScreenViewModel.QuickStartPath)))
        ];
        if (DocumentationScreen.SelectedDocument is { } document)
        {
            trail.Add((document.Title, DocumentationScreen.ShowWholeDocumentCommand));
            if (DocumentationScreen.SelectedSection is { } section && section.Title != document.Title)
            {
                trail.Add((section.Title, null));
            }
        }

        return trail;
    }
}
