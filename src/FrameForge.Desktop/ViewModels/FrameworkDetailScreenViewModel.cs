using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class FrameworkDetailScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    private IReadOnlyList<FrameworkStructureItemViewModel> selectedFrameworkStructure =
        Array.Empty<FrameworkStructureItemViewModel>();
    private string selectedFrameworkStructureMessage = "Aucun framework sélectionné.";
    private IReadOnlyList<FrameworkPrerequisiteItemViewModel> selectedFrameworkPrerequisites =
        Array.Empty<FrameworkPrerequisiteItemViewModel>();
    private string selectedFrameworkPrerequisiteMessage = "Aucun framework sélectionné.";
    private ProjectGenerationPlan? selectedFrameworkPlan;
    private CancellationTokenSource? prerequisiteCheckCancellation;
    private bool isCheckingSelectedFrameworkPrerequisites;

    public override bool IsActive => Shell.IsDetailPage;

    public bool IsSelectedFrameworkFavorite => Shell.SelectedFramework?.IsFavorite ?? false;

    public string SelectedFrameworkName => Shell.SelectedFramework?.Framework.Name ?? string.Empty;

    public string SelectedFrameworkCategory =>
        Shell.SelectedFramework is null
            ? string.Empty
            : $"{Shell.SelectedFramework.Framework.Language} · {Shell.SelectedFramework.Framework.Category}";

    public string SelectedFrameworkDescription => Shell.SelectedFramework?.Framework.Description ?? string.Empty;

    public IReadOnlyList<string> SelectedFrameworkUseCases =>
        Shell.SelectedFramework?.Framework.UseCases ?? Array.Empty<string>();

    public IReadOnlyList<string> SelectedFrameworkStrengths =>
        Shell.SelectedFramework?.Framework.Strengths ?? Array.Empty<string>();

    public IReadOnlyList<string> SelectedFrameworkLimitations =>
        Shell.SelectedFramework?.Framework.Limitations ?? Array.Empty<string>();

    public bool HasSelectedFrameworkUseCases => SelectedFrameworkUseCases.Count > 0;

    public bool HasSelectedFrameworkStrengths => SelectedFrameworkStrengths.Count > 0;

    public bool HasSelectedFrameworkLimitations => SelectedFrameworkLimitations.Count > 0;

    public IReadOnlyList<FrameworkCardViewModel> SelectedFrameworkAssociatedFrameworks =>
        Shell.SelectedFramework?.Framework.AssociatedFrameworkIds
            .Select(Shell.CatalogScreen.FindFrameworkCard)
            .OfType<FrameworkCardViewModel>()
            .ToArray()
        ?? Array.Empty<FrameworkCardViewModel>();

    public bool HasSelectedFrameworkAssociatedFrameworks =>
        SelectedFrameworkAssociatedFrameworks.Count > 0;

    public string SelectedFrameworkSupportLabel => Shell.SelectedFramework?.SupportLabel ?? string.Empty;

    public string SelectedFrameworkSupportDescription => Shell.SelectedFramework?.SupportDescription ?? string.Empty;

    public string SelectedFrameworkCreationCommand => Shell.SelectedFramework?.Framework.CreationCommand ?? string.Empty;

    public bool HasSelectedFrameworkFrameForgeCommand => Shell.SelectedFramework?.CanCreate ?? false;

    public string SelectedFrameworkFrameForgeCommand =>
        Shell.SelectedFramework is { CanCreate: true } framework
            ? $"frameforge new MonProjet --template {framework.Framework.Id} --dir ."
            : string.Empty;

    public IReadOnlyList<FrameworkStructureItemViewModel> SelectedFrameworkStructure =>
        selectedFrameworkStructure;

    public string SelectedFrameworkStructureMessage => selectedFrameworkStructureMessage;

    public bool HasSelectedFrameworkStructure => SelectedFrameworkStructure.Count > 0;

    public IReadOnlyList<FrameworkPrerequisiteItemViewModel> SelectedFrameworkPrerequisites =>
        selectedFrameworkPrerequisites;

    public string SelectedFrameworkPrerequisiteMessage => selectedFrameworkPrerequisiteMessage;

    public bool HasSelectedFrameworkPrerequisites => SelectedFrameworkPrerequisites.Count > 0;

    public bool IsCheckingSelectedFrameworkPrerequisites => isCheckingSelectedFrameworkPrerequisites;

    public bool CanCheckSelectedFrameworkPrerequisites =>
        selectedFrameworkPlan is { Tools.Count: > 0 } && !IsCheckingSelectedFrameworkPrerequisites;

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.SelectedFramework))
        {
            OnPropertyChanged(nameof(IsSelectedFrameworkFavorite));
            OnPropertyChanged(nameof(SelectedFrameworkName));
            OnPropertyChanged(nameof(SelectedFrameworkCategory));
            OnPropertyChanged(nameof(SelectedFrameworkDescription));
            OnPropertyChanged(nameof(SelectedFrameworkUseCases));
            OnPropertyChanged(nameof(SelectedFrameworkStrengths));
            OnPropertyChanged(nameof(SelectedFrameworkLimitations));
            OnPropertyChanged(nameof(HasSelectedFrameworkUseCases));
            OnPropertyChanged(nameof(HasSelectedFrameworkStrengths));
            OnPropertyChanged(nameof(HasSelectedFrameworkLimitations));
            OnPropertyChanged(nameof(SelectedFrameworkAssociatedFrameworks));
            OnPropertyChanged(nameof(HasSelectedFrameworkAssociatedFrameworks));
            OnPropertyChanged(nameof(SelectedFrameworkSupportLabel));
            OnPropertyChanged(nameof(SelectedFrameworkSupportDescription));
            OnPropertyChanged(nameof(SelectedFrameworkCreationCommand));
            OnPropertyChanged(nameof(HasSelectedFrameworkFrameForgeCommand));
            OnPropertyChanged(nameof(SelectedFrameworkFrameForgeCommand));
            RefreshFrameworkStructure();
        }
    }

    [RelayCommand]
    private void OpenAssociatedFramework(FrameworkCardViewModel? framework)
    {
        if (framework is not null)
        {
            Shell.OpenFrameworkDetailsCommand.Execute(framework);
        }
    }

    private void RefreshFrameworkStructure()
    {
        prerequisiteCheckCancellation?.Cancel();
        prerequisiteCheckCancellation = null;
        selectedFrameworkPlan = null;
        selectedFrameworkPrerequisites = Array.Empty<FrameworkPrerequisiteItemViewModel>();
        isCheckingSelectedFrameworkPrerequisites = false;
        selectedFrameworkStructure = Array.Empty<FrameworkStructureItemViewModel>();
        if (Shell.SelectedFramework is not { CanCreate: true } framework)
        {
            selectedFrameworkStructureMessage = Shell.SelectedFramework is null
                ? "Aucun framework sélectionné."
                : "Ce framework de référence ne possède pas de recette de génération.";
            selectedFrameworkPrerequisiteMessage = selectedFrameworkStructureMessage;
        }
        else
        {
            try
            {
                selectedFrameworkPlan = Shell.CreateProjectPlan(
                    framework.Framework.Id,
                    "MonProjet",
                    Path.Combine(Path.GetTempPath(), "FrameForgeDetail"));
                selectedFrameworkStructure = selectedFrameworkPlan.Files
                    .Select(file => new FrameworkStructureItemViewModel(
                        file.Path,
                        ProjectPlanLabels.FileAction(file.Action),
                        file.Purpose))
                    .ToArray();
                selectedFrameworkStructureMessage = selectedFrameworkStructure.Count == 0
                    ? "La recette ne déclare aucun fichier de structure."
                    : framework.Framework.Category == "Personnel"
                        ? "Structure déclarée par la recette personnelle, hors modules optionnels."
                        : "Structure déclarée par la recette intégrée, hors modules optionnels.";
                selectedFrameworkPrerequisites = selectedFrameworkPlan.Tools
                    .Select(tool => new FrameworkPrerequisiteItemViewModel(
                        ProjectPlanLabels.Tool(tool.Tool),
                        ProjectPlanLabels.ToolStatus(tool.Status),
                        tool.Details ?? ProjectPlanLabels.ToolStatus(tool.Status)))
                    .ToArray();
                selectedFrameworkPrerequisiteMessage = selectedFrameworkPrerequisites.Count == 0
                    ? "La recette ne déclare aucun prérequis outil."
                    : "Prérequis déclarés par la recette ; lancez la vérification pour connaître leur état sur cet appareil.";
            }
            catch (NotSupportedException exception)
            {
                selectedFrameworkStructureMessage = exception.Message;
                selectedFrameworkPrerequisiteMessage = exception.Message;
            }
        }

        OnPropertyChanged(nameof(SelectedFrameworkStructure));
        OnPropertyChanged(nameof(SelectedFrameworkStructureMessage));
        OnPropertyChanged(nameof(HasSelectedFrameworkStructure));
        OnPropertyChanged(nameof(SelectedFrameworkPrerequisites));
        OnPropertyChanged(nameof(SelectedFrameworkPrerequisiteMessage));
        OnPropertyChanged(nameof(HasSelectedFrameworkPrerequisites));
        OnPropertyChanged(nameof(IsCheckingSelectedFrameworkPrerequisites));
        OnPropertyChanged(nameof(CanCheckSelectedFrameworkPrerequisites));
        CheckSelectedFrameworkPrerequisitesCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCheckSelectedFrameworkPrerequisites))]
    private async Task CheckSelectedFrameworkPrerequisitesAsync(CancellationToken cancellationToken)
    {
        if (selectedFrameworkPlan is not { Tools.Count: > 0 } plan)
        {
            return;
        }

        using var selectionCancellation = new CancellationTokenSource();
        prerequisiteCheckCancellation = selectionCancellation;
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            selectionCancellation.Token);
        isCheckingSelectedFrameworkPrerequisites = true;
        selectedFrameworkPrerequisiteMessage = "Vérification des outils locaux…";
        OnPropertyChanged(nameof(IsCheckingSelectedFrameworkPrerequisites));
        OnPropertyChanged(nameof(SelectedFrameworkPrerequisiteMessage));
        OnPropertyChanged(nameof(CanCheckSelectedFrameworkPrerequisites));
        CheckSelectedFrameworkPrerequisitesCommand.NotifyCanExecuteChanged();

        try
        {
            var checks = await RecipeToolAvailabilityProbe.CheckAsync(plan.Tools, linkedCancellation.Token);
            if (!ReferenceEquals(selectedFrameworkPlan, plan))
            {
                return;
            }

            var checkedPlan = plan.WithToolChecks(checks);
            selectedFrameworkPlan = checkedPlan;
            selectedFrameworkPrerequisites = checkedPlan.Tools
                .Select(tool => new FrameworkPrerequisiteItemViewModel(
                    ProjectPlanLabels.Tool(tool.Tool),
                    ProjectPlanLabels.ToolStatus(tool.Status),
                    tool.Details ?? ProjectPlanLabels.ToolStatus(tool.Status)))
                .ToArray();
            OnPropertyChanged(nameof(SelectedFrameworkPrerequisites));
            var unavailableCount = checkedPlan.Tools.Count(tool =>
                tool.Status != PlannedToolStatus.Available);
            selectedFrameworkPrerequisiteMessage = unavailableCount == 0
                ? "Tous les prérequis déclarés sont disponibles."
                : $"{unavailableCount} prérequis sur {checkedPlan.Tools.Count} indisponible(s) ou non vérifié(s). Consultez le détail de chaque outil.";
        }
        catch (OperationCanceledException) when (selectionCancellation.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException)
        {
            selectedFrameworkPrerequisiteMessage = "La vérification des prérequis a été annulée.";
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or IOException
                or UnauthorizedAccessException
                or InvalidOperationException)
        {
            selectedFrameworkPrerequisiteMessage = $"Impossible de vérifier les prérequis : {exception.Message}";
        }
        finally
        {
            if (ReferenceEquals(prerequisiteCheckCancellation, selectionCancellation))
            {
                prerequisiteCheckCancellation = null;
                isCheckingSelectedFrameworkPrerequisites = false;
                OnPropertyChanged(nameof(IsCheckingSelectedFrameworkPrerequisites));
                OnPropertyChanged(nameof(SelectedFrameworkPrerequisiteMessage));
                OnPropertyChanged(nameof(CanCheckSelectedFrameworkPrerequisites));
                CheckSelectedFrameworkPrerequisitesCommand.NotifyCanExecuteChanged();
            }
        }
    }
}

public sealed record FrameworkStructureItemViewModel(string Path, string Action, string Purpose);

public sealed record FrameworkPrerequisiteItemViewModel(string Name, string Status, string Details);
