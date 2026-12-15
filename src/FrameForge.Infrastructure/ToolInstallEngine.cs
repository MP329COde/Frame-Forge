using System.Security.Cryptography;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record InstallProcessRequest(InstallVector Vector, TimeSpan Timeout);

public sealed record InstallProcessResult(bool Started, int? ExitCode, bool TimedOut, string Failure);

/// <summary>Lance un vecteur déjà validé. Les tests utilisent un faux exécuteur ; rien n'est installé.</summary>
public interface IInstallProcessRunner
{
    public Task<InstallProcessResult> RunAsync(InstallProcessRequest request, Action<string> onOutputLine, CancellationToken cancellationToken);
}

public interface IInstallDownloader
{
    public Task<byte[]> DownloadAsync(Uri url, long maximumBytes, CancellationToken cancellationToken);
}

public sealed record InstallJournalEntry(DateTimeOffset At, string ToolId, string MethodId, string Event, string Detail);

public interface IInstallJournal
{
    public void Append(InstallJournalEntry entry);
}

public enum ToolInstallOutcome
{
    DryRun,
    Blocked,
    NotConfirmed,
    NetworkNotAllowed,
    Cancelled,
    TimedOut,
    HashMismatch,
    Failed,
    Verified,
    InstalledNeedsNewTerminal,
    InstalledNotDetected
}

public sealed record ToolInstallOptions
{
    public bool DryRun { get; init; }

    /// <summary>Consentement réseau, distinct de la confirmation d'installation.</summary>
    public bool AllowNetwork { get; init; }

    /// <summary>Confirmation explicite de ce plan et de cette méthode.</summary>
    public bool Confirmed { get; init; }

    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(20);
}

public sealed record ToolInstallProgress(int StepNumber, int StepCount, string Message, bool IsOutput);

public sealed record ToolInstallResult(ToolInstallOutcome Outcome, string Message, IReadOnlyList<string> Output)
{
    public bool Succeeded => Outcome is ToolInstallOutcome.Verified or ToolInstallOutcome.InstalledNeedsNewTerminal or ToolInstallOutcome.InstalledNotDetected;
}

public sealed class ToolInstallEngine(
    ToolchainCatalog catalog,
    IInstallProcessRunner runner,
    IInstallDownloader downloader,
    Func<CancellationToken, Task<LocalEnvironmentDiagnostic>> diagnose,
    IInstallJournal? journal = null)
{
    public const int MaximumKeptOutputLines = 400;
    public const int MaximumLineLength = 400;
    public const long MaximumScriptBytes = 2 * 1024 * 1024;
    public const long MaximumBinaryBytes = 128L * 1024 * 1024;

    public async Task<ToolInstallResult> ExecuteAsync(
        ToolInstallPlan plan,
        ToolInstallOptions options,
        IProgress<ToolInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(options);
        var output = new List<string>();
        var toolId = plan.Tool.Id;
        var methodId = plan.Method.Id;
        void Log(string kind, string detail)
        {
            try
            {
                journal?.Append(new InstallJournalEntry(DateTimeOffset.UtcNow, toolId, methodId, kind, Truncate(detail)));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Le journal est utile mais ne doit jamais faire échouer une installation.
            }
        }

        ToolInstallResult Finish(ToolInstallOutcome outcome, string message)
        {
            Log(outcome.ToString(), message);
            return new ToolInstallResult(outcome, message, output);
        }

        if (catalog.FindMethod(toolId, methodId, plan.Os) is not { } declared || !ReferenceEquals(declared, plan.Method))
        {
            return Finish(ToolInstallOutcome.Blocked, "Ce plan ne provient pas de la matrice officielle ; il est refusé.");
        }

        if (!plan.CanExecute)
        {
            return Finish(ToolInstallOutcome.Blocked, plan.BlockedReason ?? "Plan non exécutable.");
        }

        if (plan.Method.Admin == ToolchainAdminLevel.Required)
        {
            return Finish(ToolInstallOutcome.Blocked, "Cette méthode exige les droits administrateur : FrameForge ne l'exécute pas.");
        }

        foreach (var planned in plan.Steps)
        {
            if (!plan.Method.Steps.Any(step => ReferenceEquals(step, planned.Step)))
            {
                return Finish(ToolInstallOutcome.Blocked, "Étape absente de la matrice ; plan refusé.");
            }
        }

        if (options.DryRun)
        {
            foreach (var step in plan.Steps)
            {
                output.Add($"[simulation] {step.Number}. {step.CommandLine}");
            }

            return Finish(ToolInstallOutcome.DryRun, "Simulation : aucune commande n'a été exécutée.");
        }

        if (!options.Confirmed)
        {
            return Finish(ToolInstallOutcome.NotConfirmed, "Confirmation explicite requise avant toute installation.");
        }

        if (plan.Method.Network && !options.AllowNetwork)
        {
            return Finish(ToolInstallOutcome.NetworkNotAllowed, $"Accès réseau non autorisé. Hôtes concernés : {string.Join(", ", plan.NetworkHosts)}.");
        }

        using var overall = new CancellationTokenSource(options.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, overall.Token);
        var token = linked.Token;
        var deadline = DateTimeOffset.UtcNow + options.Timeout;
        Log("Start", $"{plan.Steps.Count} étape(s)");
        try
        {
            foreach (var planned in plan.Steps)
            {
                token.ThrowIfCancellationRequested();
                progress?.Report(new ToolInstallProgress(planned.Number, plan.Steps.Count, planned.Step.Description, false));
                Log("Step", planned.CommandLine);
                var remaining = deadline - DateTimeOffset.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    throw new OperationCanceledException();
                }

                var failure = await RunStepAsync(planned, remaining, line =>
                {
                    lock (output)
                    {
                        if (output.Count < MaximumKeptOutputLines)
                        {
                            output.Add(line);
                        }
                    }

                    progress?.Report(new ToolInstallProgress(planned.Number, plan.Steps.Count, line, true));
                }, token);
                if (failure is { } result)
                {
                    return Finish(result.Outcome, result.Message);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Finish(ToolInstallOutcome.Cancelled, "Installation annulée. Les étapes déjà terminées ne sont pas annulées automatiquement : consultez la section de désinstallation du plan.");
        }
        catch (OperationCanceledException)
        {
            return Finish(ToolInstallOutcome.TimedOut, "Délai maximal dépassé ; l'installation a été interrompue.");
        }

        var verifyTool = catalog.FindTool(plan.Method.VerifiesTool ?? toolId)!;
        try
        {
            var diagnostic = await diagnose(cancellationToken);
            var detected = verifyTool.CheckNames.All(name =>
                diagnostic.Checks.Any(check => check.Name == name && check.Available));
            if (detected)
            {
                return Finish(ToolInstallOutcome.Verified, $"{verifyTool.Name} est détecté par le diagnostic local.");
            }
        }
        catch (OperationCanceledException)
        {
            return Finish(ToolInstallOutcome.Cancelled, "Vérification annulée ; l'installation a été effectuée mais n'est pas confirmée.");
        }

        return plan.Method.NeedsNewTerminal
            ? Finish(ToolInstallOutcome.InstalledNeedsNewTerminal, $"Installation terminée, mais {verifyTool.Name} n'est pas encore visible : ouvrez un nouveau terminal (ou redémarrez FrameForge) pour que le PATH soit relu, puis relancez le diagnostic.")
            : Finish(ToolInstallOutcome.InstalledNotDetected, $"Installation terminée mais {verifyTool.Name} n'est pas détecté. Relancez le diagnostic ; sinon consultez le journal.");
    }

    private async Task<(ToolInstallOutcome Outcome, string Message)?> RunStepAsync(
        ToolInstallPlanStep planned,
        TimeSpan remaining,
        Action<string> onLine,
        CancellationToken cancellationToken)
    {
        var step = planned.Step;
        string? directory = null;
        try
        {
            string? file = null;
            if (step.Kind is ToolchainStepKind.DownloadScript or ToolchainStepKind.DownloadBinary)
            {
                var limit = step.Kind == ToolchainStepKind.DownloadScript ? MaximumScriptBytes : MaximumBinaryBytes;
                var bytes = await downloader.DownloadAsync(new Uri(step.Url!), limit, cancellationToken);
                var actual = Convert.ToHexStringLower(SHA256.HashData(bytes));
                if (!string.Equals(actual, step.Sha256, StringComparison.Ordinal))
                {
                    return (ToolInstallOutcome.HashMismatch,
                        $"Empreinte SHA-256 différente de celle épinglée : attendue {step.Sha256}, reçue {actual}. Rien n'a été exécuté.");
                }

                onLine($"Empreinte SHA-256 vérifiée : {actual}");
                directory = Directory.CreateTempSubdirectory("frameforge-setup-").FullName;
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }

                var name = step.Kind == ToolchainStepKind.DownloadScript
                    ? (step.Interpreter == "powershell" ? "script.ps1" : "script.sh")
                    : (OperatingSystem.IsWindows() ? "installer.exe" : "installer");
                file = Path.Combine(directory, name);
                await using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await stream.WriteAsync(bytes, cancellationToken);
                }

                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }

            var vector = InstallVectorPolicy.ToVector(step, file);
            var result = await runner.RunAsync(new InstallProcessRequest(vector, remaining), onLine, cancellationToken);
            if (result.TimedOut)
            {
                return (ToolInstallOutcome.TimedOut, "Délai maximal dépassé ; l'étape a été interrompue.");
            }

            if (!result.Started)
            {
                return (ToolInstallOutcome.Failed, $"Impossible de lancer l'étape {planned.Number} : {result.Failure}");
            }

            return result.ExitCode == 0
                ? null
                : (ToolInstallOutcome.Failed, $"L'étape {planned.Number} a échoué (code {result.ExitCode?.ToString() ?? "inconnu"}). {result.Failure}".TrimEnd());
        }
        catch (UnauthorizedInstallVectorException exception)
        {
            return (ToolInstallOutcome.Blocked, exception.Message);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (ToolInstallOutcome.Failed, $"Étape {planned.Number} impossible : {exception.Message}");
        }
        finally
        {
            if (directory is not null)
            {
                try
                {
                    Directory.Delete(directory, true);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    onLine($"Dossier temporaire non supprimé : {directory}");
                }
            }
        }
    }

    private static string Truncate(string value) => value.Length <= MaximumLineLength ? value : value[..MaximumLineLength] + "…";
}
