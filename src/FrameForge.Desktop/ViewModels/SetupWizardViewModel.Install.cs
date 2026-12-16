using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class SetupWizardViewModel
{
    [RelayCommand]
    public async Task StartInstallAsync()
    {
        var queue = Tools.Where(tool => tool.IsQueued && tool.SelectedOption is { IsAutomated: true }).ToArray();
        if (queue.Length == 0 || IsInstalling)
        {
            return;
        }

        Step = SetupWizardStep.Progress;
        IsInstalling = true;
        Log.Clear();
        ProgressValue = 0;
        installCancellation = new CancellationTokenSource();
        var lines = new List<string>();
        var done = 0;
        try
        {
            foreach (var item in queue)
            {
                var option = item.SelectedOption!;
                CurrentActionText = $"{item.Name} — {option.Label}";
                AppendLog($"== {item.Name} : {option.Label} ==");
                var plan = ToolInstallPlanner.Plan(services.Toolchains, item.Status.Tool.Id, option.Method.Id, services.Os, services.Architecture, report);
                var progress = new Progress<ToolInstallProgress>(update =>
                {
                    AppendLog(update.IsOutput ? "    " + update.Message : $"[{update.StepNumber}/{update.StepCount}] {update.Message}");
                    CurrentActionText = $"{item.Name} — étape {update.StepNumber}/{update.StepCount}";
                });
                var result = await services.EngineFactory().ExecuteAsync(
                    plan,
                    new ToolInstallOptions { Confirmed = item.Confirmed, AllowNetwork = item.NetworkConsent },
                    progress,
                    installCancellation.Token);
                item.Succeeded = result.Succeeded;
                item.ResultText = result.Message;
                foreach (var line in result.Output.TakeLast(40))
                {
                    item.Log.Add(line);
                }

                AppendLog(result.Message);
                lines.Add($"{(result.Succeeded ? "Réussi" : "Non réalisé")} — {item.Name} : {result.Message}");
                if (result.Succeeded && plan.Profile is { } profile)
                {
                    PrepareProfileOffer(item, plan, profile);
                }

                done++;
                ProgressValue = done * 100.0 / queue.Length;
                if (result.Outcome == ToolInstallOutcome.Cancelled)
                {
                    break;
                }
            }
        }
        finally
        {
            IsInstalling = false;
            installCancellation.Dispose();
            installCancellation = null;
        }

        SummaryText = string.Join('\n', lines);
        Step = SetupWizardStep.Summary;
        services.Choices.MarkWizardCompleted();
        foreach (var item in queue)
        {
            item.Decision = SetupToolDecision.Undecided;
        }

        RefreshCounters();
    }

    [RelayCommand]
    private void CancelInstall()
    {
        installCancellation?.Cancel();
        CurrentActionText = "Annulation demandée…";
    }

    private void AppendLog(string line)
    {
        Log.Add(line);
        while (Log.Count > MaximumLogLines)
        {
            Log.RemoveAt(0);
        }
    }

    private static void PrepareProfileOffer(SetupToolItemViewModel item, ToolInstallPlan plan, ToolchainProfileBlock profile)
    {
        var path = ShellProfileEditor.DetectProfilePath(Environment.GetEnvironmentVariable("SHELL"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        item.ProfileMessage = profile.Explanation;
        item.ProfilePreview = path is null
            ? "Votre shell n'est pas reconnu : copiez ces lignes dans votre profil.\n" + string.Join('\n', profile.Lines)
            : ShellProfileEditor.Preview(path, plan.Tool.Id, profile).DiffText;
        item.ProfileTargetPath = path;
        item.ProfileLines = profile;
        item.ProfileToolId = plan.Tool.Id;
    }

    /// <summary>Ajoute le bloc au profil, uniquement sur action explicite après l'aperçu du diff exact.</summary>
    [RelayCommand]
    private void AcceptProfile(SetupToolItemViewModel? item)
    {
        if (item?.ProfileTargetPath is null || item.ProfileLines is null || item.ProfileToolId is null)
        {
            return;
        }

        try
        {
            var result = ShellProfileEditor.Apply(ShellProfileEditor.Preview(item.ProfileTargetPath, item.ProfileToolId, item.ProfileLines));
            item.ProfileMessage = result.Message + (result.BackupPath is null ? string.Empty : $" Sauvegarde : {result.BackupPath}");
            item.ProfileTargetPath = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            item.ProfileMessage = $"Profil non modifié : {exception.Message}";
        }
    }
}
