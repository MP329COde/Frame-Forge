using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public enum SetupWizardStep
{
    Analysis,
    Choice,
    Progress,
    Summary
}

/// <summary>Dépendances de l'assistant, injectables pour les tests (aucun test n'installe quoi que ce soit).</summary>
public sealed record SetupWizardServices(
    ToolchainCatalog Toolchains,
    RecipeCatalog Recipes,
    LocalEnvironmentDoctor Doctor,
    ToolSetupChoiceStore Choices,
    Func<ToolInstallEngine> EngineFactory,
    ToolchainOs Os,
    string Architecture)
{
    public static SetupWizardServices CreateDefault(LocalEnvironmentDoctor? doctor = null)
    {
        doctor ??= new LocalEnvironmentDoctor();
        var toolchains = ToolchainCatalog.LoadEmbedded();
        return new SetupWizardServices(
            toolchains,
            RecipeCatalog.LoadEmbedded(),
            doctor,
            new ToolSetupChoiceStore(),
            () => new ToolInstallEngine(toolchains, new LocalInstallProcessRunner(), new HttpInstallDownloader(),
                token => doctor.CheckAsync(token), new FileInstallJournal()),
            ToolchainCatalog.CurrentOs() ?? ToolchainOs.Linux,
            ToolSetupAnalyzer.CurrentArchitecture());
    }
}

/// <summary>
/// Assistant « Préparer mon poste ». Chaque étape est facultative : l'utilisateur peut ignorer un outil, tout
/// ignorer ou terminer sans rien installer, sans que le reste de l'application soit bloqué.
/// </summary>
public sealed partial class SetupWizardViewModel : ScreenViewModel
{
    public const string PageName = "Préparer mon poste";
    private const int MaximumLogLines = 500;

    private readonly SetupWizardServices services;
    private CancellationTokenSource? installCancellation;
    private ToolSetupReport? report;
    private IReadOnlySet<string> unavailableToolIds = new HashSet<string>(StringComparer.Ordinal);

    public SetupWizardViewModel(MainWindowViewModel shell, SetupWizardServices? services = null)
        : base(shell)
    {
        this.services = services ?? SetupWizardServices.CreateDefault();
    }

    public override bool IsActive => Shell.CurrentPage == PageName;

    public ObservableCollection<SetupToolItemViewModel> Tools { get; } = [];

    public ObservableCollection<SetupToolItemViewModel> AttentionTools { get; } = [];

    public ObservableCollection<string> Log { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnalysisStep), nameof(IsChoiceStep), nameof(IsProgressStep), nameof(IsSummaryStep), nameof(StepNumber), nameof(StepTitle))]
    private SetupWizardStep step = SetupWizardStep.Analysis;

    [ObservableProperty]
    private bool isAnalyzing;

    [ObservableProperty]
    private bool isInstalling;

    [ObservableProperty]
    private string statusMessage = "Aucune analyse lancée.";

    [ObservableProperty]
    private string currentActionText = string.Empty;

    [ObservableProperty]
    private double progressValue;

    [ObservableProperty]
    private string summaryText = string.Empty;

    [ObservableProperty]
    private string? errorMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReminder))]
    private string reminderText = string.Empty;

    public bool IsAnalysisStep => Step == SetupWizardStep.Analysis;

    public bool IsChoiceStep => Step == SetupWizardStep.Choice;

    public bool IsProgressStep => Step == SetupWizardStep.Progress;

    public bool IsSummaryStep => Step == SetupWizardStep.Summary;

    public int StepNumber => (int)Step + 1;

    public string StepTitle => Step switch
    {
        SetupWizardStep.Analysis => "Analyse de votre poste",
        SetupWizardStep.Choice => "Choisissez ce que vous voulez installer",
        SetupWizardStep.Progress => "Installation en cours",
        _ => "Récapitulatif"
    };

    public bool HasReminder => ReminderText.Length > 0;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public int QueuedCount => Tools.Count(tool => tool.IsQueued);

    public bool HasQueue => QueuedCount > 0;

    public bool HasAttentionTools => AttentionTools.Count > 0;

    public bool AllReady => IsChoiceStep && !HasAttentionTools;

    public string QueueButtonText => QueuedCount == 0 ? "Lancer l'installation" : $"Lancer l'installation ({QueuedCount})";

    public string FinishWithoutInstallingText => "Terminer sans rien installer";

    public ToolSetupChoices SavedChoices => services.Choices.Load();

    /// <summary>Signale que l'état réel des outils a été mis à jour (analyse ou rappel).</summary>
    public event EventHandler? AvailabilityChanged;

    /// <summary>
    /// Explication affichée quand une recette dépend d'un outil absent ou ignoré ; calculée à partir des outils
    /// réellement requis par la recette. La recette reste visible, jamais cachée ni en erreur brute.
    /// </summary>
    public string? LimitationForRecipe(string recipeId)
    {
        var recipe = services.Recipes.FindById(recipeId);
        if (recipe is null)
        {
            return null;
        }

        var missing = ToolLimitationAdvisor.RequiredToolIds(recipe)
            .Where(id => unavailableToolIds.Contains(id))
            .Select(id => services.Toolchains.FindTool(id)?.Name)
            .OfType<string>()
            .ToArray();
        return missing.Length == 0
            ? null
            : $"La recette {recipe.Name} a besoin de : {string.Join(", ", missing)}. Cet outil est absent ou ignoré, la génération est donc indisponible pour l'instant. Le reste de l'application fonctionne.";
    }

    private void SetUnavailable(ToolSetupReport source)
    {
        unavailableToolIds = source.Tools.Where(tool => tool.NeedsAttention).Select(tool => tool.Tool.Id).ToHashSet(StringComparer.Ordinal);
        AvailabilityChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));
}
