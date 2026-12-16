using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class RecentProjectCardViewModel : ObservableObject
{
    [ObservableProperty]
    private string branchLabel;

    [ObservableProperty]
    private string stateLabel;

    public RecentProjectCardViewModel(RecentProject project, FrameworkDefinition? framework)
    {
        Project = project;
        StackLabel = project.TemplateId == ProjectsScreenViewModel.ExistingFolderUnknownTemplateId
            ? "Dossier existant · type non identifié"
            : framework is null
                ? $"{project.TemplateId} · Modèle indisponible"
                : $"{framework.Name} · {framework.Language}";
        var folderExists = Directory.Exists(project.ProjectPath);
        branchLabel = folderExists ? "Vérification…" : "—";
        stateLabel = folderExists ? "Vérification…" : "Dossier manquant";
    }

    public RecentProject Project { get; }

    public string StackLabel { get; }

    public string GeneratedAtLabel => Project.GeneratedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public bool CanOpen => Directory.Exists(Project.ProjectPath);

    public async Task RefreshRepositoryStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var status = await ProjectRepositoryStatusProbe.InspectAsync(Project.ProjectPath, cancellationToken);
            BranchLabel = status.Branch;
            StateLabel = status.State;
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or InvalidOperationException)
        {
            BranchLabel = "—";
            StateLabel = "État du projet indisponible";
        }
    }
}
