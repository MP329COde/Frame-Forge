using System.ComponentModel;
using FrameForge.Core;

namespace FrameForge.Desktop.ViewModels;

public sealed class FrameworkDetailScreenViewModel(MainWindowViewModel shell) : ScreenViewModel(shell)
{
    private IReadOnlyList<FrameworkStructureItemViewModel> selectedFrameworkStructure =
        Array.Empty<FrameworkStructureItemViewModel>();
    private string selectedFrameworkStructureMessage = "Aucun framework sélectionné.";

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
            OnPropertyChanged(nameof(SelectedFrameworkSupportLabel));
            OnPropertyChanged(nameof(SelectedFrameworkSupportDescription));
            OnPropertyChanged(nameof(SelectedFrameworkCreationCommand));
            OnPropertyChanged(nameof(HasSelectedFrameworkFrameForgeCommand));
            OnPropertyChanged(nameof(SelectedFrameworkFrameForgeCommand));
            RefreshFrameworkStructure();
        }
    }

    private void RefreshFrameworkStructure()
    {
        selectedFrameworkStructure = Array.Empty<FrameworkStructureItemViewModel>();
        if (Shell.SelectedFramework is not { CanCreate: true } framework)
        {
            selectedFrameworkStructureMessage = Shell.SelectedFramework is null
                ? "Aucun framework sélectionné."
                : "Ce framework de référence ne possède pas de recette de génération.";
        }
        else
        {
            try
            {
                var plan = ProjectGenerationPlanner.CreatePlan(
                    framework.Framework.Id,
                    "MonProjet",
                    Path.Combine(Path.GetTempPath(), "FrameForgeDetail"));
                selectedFrameworkStructure = plan.Files
                    .Select(file => new FrameworkStructureItemViewModel(
                        file.Path,
                        ProjectPlanLabels.FileAction(file.Action),
                        file.Purpose))
                    .ToArray();
                selectedFrameworkStructureMessage = selectedFrameworkStructure.Count == 0
                    ? "La recette ne déclare aucun fichier de structure."
                    : "Structure déclarée par la recette intégrée, hors modules optionnels.";
            }
            catch (NotSupportedException exception)
            {
                selectedFrameworkStructureMessage = exception.Message;
            }
        }

        OnPropertyChanged(nameof(SelectedFrameworkStructure));
        OnPropertyChanged(nameof(SelectedFrameworkStructureMessage));
        OnPropertyChanged(nameof(HasSelectedFrameworkStructure));
    }
}

public sealed record FrameworkStructureItemViewModel(string Path, string Action, string Purpose);
