using System.ComponentModel;
using System.Diagnostics;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record LocalEnvironmentCheck(
    string Name,
    string Scope,
    bool Available,
    bool Required,
    string Details);

public sealed record LocalEnvironmentDiagnostic(IReadOnlyList<LocalEnvironmentCheck> Checks)
{
    public bool HasRequiredTools => Checks.All(check => !check.Required || check.Available);
}

public sealed record DiagnosticCommandResult(
    bool Started,
    int? ExitCode,
    string StandardOutput,
    string StandardError,
    string FailureDetails)
{
    public string GetFailureDetails(string fallback)
    {
        if (!string.IsNullOrWhiteSpace(FailureDetails))
        {
            return FailureDetails;
        }

        if (!string.IsNullOrWhiteSpace(StandardError))
        {
            return StandardError.Trim();
        }

        if (!string.IsNullOrWhiteSpace(StandardOutput))
        {
            return StandardOutput.Trim();
        }

        return fallback;
    }
}

public interface ILocalDiagnosticCommandRunner
{
    public Task<DiagnosticCommandResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}

public sealed class LocalEnvironmentDoctor
{
    private readonly ILocalDiagnosticCommandRunner commandRunner;

    public LocalEnvironmentDoctor()
        : this(new LocalDiagnosticCommandRunner())
    {
    }

    public LocalEnvironmentDoctor(ILocalDiagnosticCommandRunner commandRunner)
    {
        ArgumentNullException.ThrowIfNull(commandRunner);
        this.commandRunner = commandRunner;
    }

    public async Task<LocalEnvironmentDiagnostic> CheckAsync(CancellationToken cancellationToken = default)
    {
        var checks = new List<LocalEnvironmentCheck>();
        var dotnet = await commandRunner.RunAsync("dotnet", ["--list-sdks"], cancellationToken);
        var sdkVersions = dotnet.StandardOutput
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
            .Where(versionText => Version.TryParse(versionText, out var version) && version.Major == 10)
            .ToArray();
        var hasDotnet10 = dotnet.ExitCode == 0 && sdkVersions.Length > 0;
        checks.Add(new LocalEnvironmentCheck(
            ".NET SDK 10",
            "Recettes ASP.NET Core et Avalonia",
            hasDotnet10,
            true,
            hasDotnet10
                ? $"Disponible : {string.Join(", ", sdkVersions)}"
                : dotnet.GetFailureDetails("Aucun SDK .NET 10 détecté.")));

        if (dotnet.Started && dotnet.ExitCode == 0)
        {
            var avaloniaTemplates = await commandRunner.RunAsync(
                "dotnet",
                ["new", "list", "avalonia"],
                cancellationToken);
            var hasAvaloniaTemplate = avaloniaTemplates.ExitCode == 0
                && avaloniaTemplates.StandardOutput.Contains("avalonia.app", StringComparison.OrdinalIgnoreCase);
            checks.Add(new LocalEnvironmentCheck(
                "Modèle Avalonia",
                "Recette Avalonia",
                hasAvaloniaTemplate,
                true,
                hasAvaloniaTemplate
                    ? "Le modèle avalonia.app est installé."
                    : avaloniaTemplates.GetFailureDetails("Le modèle avalonia.app n'est pas installé.")));
        }
        else
        {
            checks.Add(new LocalEnvironmentCheck(
                "Modèle Avalonia",
                "Recette Avalonia",
                false,
                true,
                "Impossible à vérifier sans le SDK .NET."));
        }

        var node = await commandRunner.RunAsync("node", ["--version"], cancellationToken);
        checks.Add(new LocalEnvironmentCheck(
            "Node.js",
            "Recette React",
            node.ExitCode == 0,
            false,
            node.ExitCode == 0 ? node.StandardOutput.Trim() : node.GetFailureDetails("Node.js est introuvable.")));

        var npm = await commandRunner.RunAsync("npm", ["--version"], cancellationToken);
        checks.Add(new LocalEnvironmentCheck(
            "npm",
            "Recette React",
            npm.ExitCode == 0,
            false,
            npm.ExitCode == 0 ? npm.StandardOutput.Trim() : npm.GetFailureDetails("npm est introuvable.")));

        return new LocalEnvironmentDiagnostic(Array.AsReadOnly(checks.ToArray()));
    }
}

internal sealed class LocalDiagnosticCommandRunner : ILocalDiagnosticCommandRunner
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(10);

    public async Task<DiagnosticCommandResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        ProcessCommand command;
        try
        {
            command = ProcessCommandResolver.Resolve(executable, arguments);
        }
        catch (FileNotFoundException exception)
        {
            return new DiagnosticCommandResult(false, null, string.Empty, string.Empty, exception.Message);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = command.Executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new DiagnosticCommandResult(
                    false,
                    null,
                    string.Empty,
                    string.Empty,
                    $"Impossible de démarrer {executable}.");
            }
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            return new DiagnosticCommandResult(
                false,
                null,
                string.Empty,
                string.Empty,
                $"{executable} est introuvable.");
        }

        var outputTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var timeoutSource = new CancellationTokenSource(CommandTimeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);
        try
        {
            await process.WaitForExitAsync(linkedSource.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StopProcess(process);
            await Task.WhenAll(outputTask, errorTask);
            throw;
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested)
        {
            StopProcess(process);
            await Task.WhenAll(outputTask, errorTask);
            return new DiagnosticCommandResult(
                false,
                null,
                outputTask.Result,
                errorTask.Result,
                $"{executable} a dépassé le délai de {CommandTimeout.TotalSeconds:0} secondes.");
        }

        return new DiagnosticCommandResult(
            true,
            process.ExitCode,
            await outputTask,
            await errorTask,
            string.Empty);
    }

    private static void StopProcess(Process process)
    {
        if (!process.HasExited)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
        }
    }
}
