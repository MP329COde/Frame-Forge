using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class SetupWizardViewModel
{
    /// <summary>Ouvre l'assistant et lance l'analyse réelle du poste.</summary>
    [RelayCommand]
    public async Task OpenAsync()
    {
        Shell.OpenSetupWizardPage();
        await AnalyzeAsync(CancellationToken.None);
    }

    [RelayCommand]
    public async Task AnalyzeAsync(CancellationToken cancellationToken)
    {
        if (IsAnalyzing || IsInstalling)
        {
            return;
        }

        Step = SetupWizardStep.Analysis;
        IsAnalyzing = true;
        ErrorMessage = null;
        StatusMessage = "Analyse en cours : aucun fichier n'est modifié et rien n'est téléchargé.";
        Tools.Clear();
        AttentionTools.Clear();
        try
        {
            var diagnostic = await services.Doctor.CheckAsync(cancellationToken);
            var choices = services.Choices.Load();
            report = ToolSetupAnalyzer.Analyze(services.Toolchains, diagnostic, services.Os, services.Architecture, choices.SkippedToolIds);
            SetUnavailable(report);
            foreach (var status in report.Tools)
            {
                var options = status.Methods
                    .Select(method => new SetupMethodOptionViewModel(
                        ToolInstallPlanner.Plan(services.Toolchains, status.Tool.Id, method.Id, services.Os, services.Architecture, report)))
                    .OrderBy(option => (int)option.Method.Rank)
                    .ToArray();
                var item = new SetupToolItemViewModel(status, options, ToolLimitationAdvisor.For(services.Toolchains, services.Recipes, status.Tool.Id));
                Tools.Add(item);
                if (item.NeedsAttention)
                {
                    AttentionTools.Add(item);
                }
            }

            RefreshCounters();
            StatusMessage = AttentionTools.Count == 0
                ? "Tout est prêt : tous les outils connus sont présents."
                : $"{AttentionTools.Count} outil(s) absent(s) ou trop ancien(s) sur {Tools.Count} analysés. Rien n'est obligatoire.";
            UpdateReminder();
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Analyse annulée.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            ErrorMessage = $"L'analyse a échoué : {exception.Message}";
            StatusMessage = ErrorMessage;
        }
        finally
        {
            IsAnalyzing = false;
        }
    }

    [RelayCommand]
    private void ContinueToChoices()
    {
        Step = AttentionTools.Count == 0 ? SetupWizardStep.Summary : SetupWizardStep.Choice;
        if (Step == SetupWizardStep.Summary)
        {
            SummaryText = "Rien à installer : votre poste est prêt.";
        }
    }

    [RelayCommand]
    private void SkipTool(SetupToolItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        services.Choices.Skip(item.Status.Tool.Id);
        item.Decision = SetupToolDecision.Skipped;
        RefreshCounters();
        UpdateReminder();
    }

    [RelayCommand]
    private void RestoreTool(SetupToolItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        services.Choices.Unskip(item.Status.Tool.Id);
        item.Decision = SetupToolDecision.Undecided;
        RefreshCounters();
        UpdateReminder();
    }

    [RelayCommand]
    private void QueueTool(SetupToolItemViewModel? item)
    {
        if (item is null || !item.CanQueue)
        {
            return;
        }

        services.Choices.Unskip(item.Status.Tool.Id);
        item.Decision = SetupToolDecision.Queued;
        RefreshCounters();
    }

    [RelayCommand]
    private void UnqueueTool(SetupToolItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        item.Decision = SetupToolDecision.Undecided;
        RefreshCounters();
    }

    /// <summary>« Ignorer pour l'instant » : ferme l'assistant sans rien installer ni mémoriser de refus par outil.</summary>
    [RelayCommand]
    private void IgnoreForNow() => Close(skipAll: false);

    /// <summary>« Terminer sans rien installer » : mémorise tous les outils manquants comme ignorés.</summary>
    [RelayCommand]
    private void FinishWithoutInstalling() => Close(skipAll: true);

    [RelayCommand]
    private void Finish() => Close(skipAll: false);

    /// <summary>Efface tous les refus mémorisés et relance l'analyse.</summary>
    [RelayCommand]
    private async Task ClearChoicesAsync()
    {
        services.Choices.Reset();
        await AnalyzeAsync(CancellationToken.None);
        Shell.ShowToast("Les refus mémorisés sont effacés : l'assistant proposera de nouveau ces outils.", ToastSeverity.Info);
    }

    private void Close(bool skipAll)
    {
        if (IsInstalling)
        {
            return;
        }

        if (skipAll)
        {
            foreach (var item in AttentionTools.Where(tool => !tool.IsSkipped))
            {
                services.Choices.Skip(item.Status.Tool.Id);
                item.Decision = SetupToolDecision.Skipped;
            }
        }

        services.Choices.MarkWizardCompleted();
        UpdateReminder();
        Shell.ReturnFromSetupWizard();
    }

    private void RefreshCounters()
    {
        OnPropertyChanged(nameof(QueuedCount));
        OnPropertyChanged(nameof(HasQueue));
        OnPropertyChanged(nameof(QueueButtonText));
        OnPropertyChanged(nameof(HasAttentionTools));
        OnPropertyChanged(nameof(AllReady));
    }

    private void UpdateReminder()
    {
        var pending = Tools.Count(tool => tool.NeedsAttention);
        ReminderText = pending == 0
            ? string.Empty
            : $"{pending} outil(s) absent(s) ou ignorés : certaines recettes peuvent être indisponibles. Vous pouvez préparer votre poste quand vous le souhaitez.";
    }

    /// <summary>Premier lancement : vrai tant que l'assistant n'a jamais été terminé ni refusé.</summary>
    public bool ShouldOpenAtFirstLaunch => !services.Choices.Load().WizardCompleted;

    /// <summary>Analyse silencieuse pour le rappel discret de l'Accueil et du Diagnostic.</summary>
    public async Task RefreshReminderAsync(CancellationToken cancellationToken = default)
    {
        if (IsAnalyzing || IsInstalling || Tools.Count > 0)
        {
            return;
        }

        try
        {
            var diagnostic = await services.Doctor.CheckAsync(cancellationToken);
            var choices = services.Choices.Load();
            var silent = ToolSetupAnalyzer.Analyze(services.Toolchains, diagnostic, services.Os, services.Architecture, choices.SkippedToolIds);
            SetUnavailable(silent);
            var pending = silent.Tools.Count(tool => tool.NeedsAttention);
            ReminderText = pending == 0
                ? string.Empty
                : $"{pending} outil(s) absent(s) ou ignorés : certaines recettes peuvent être indisponibles. Vous pouvez préparer votre poste quand vous le souhaitez.";
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or InvalidOperationException)
        {
            ReminderText = string.Empty;
        }
    }
}
