using System.ComponentModel;
using System.Diagnostics;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Services;

public sealed record ProjectRepositoryStatus(string Branch, string State);

public static class ProjectRepositoryStatusProbe
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    public static async Task<ProjectRepositoryStatus> InspectAsync(
        string projectPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
        if (!Path.IsPathFullyQualified(projectPath))
        {
            return new("—", "Chemin invalide");
        }

        if (!Directory.Exists(projectPath))
        {
            return new("—", "Dossier manquant");
        }

        var gitDirectory = Path.Combine(projectPath, ".git");
        if (!Directory.Exists(gitDirectory) && !File.Exists(gitDirectory))
        {
            return new("Sans dépôt Git", "Dossier présent");
        }

        ProcessCommand command;
        try
        {
            command = ProcessCommandResolver.Resolve(
                "git",
                ["-C", projectPath, "branch", "--show-current"]);
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or IOException
                or InvalidOperationException)
        {
            return new("Git indisponible", "Dépôt Git non vérifiable");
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
                return new("Git indisponible", "Dépôt Git non vérifiable");
            }
        }
        catch (Exception exception) when (
            exception is Win32Exception
                or IOException
                or UnauthorizedAccessException
                or InvalidOperationException)
        {
            return new("Git indisponible", "Dépôt Git non vérifiable");
        }

        var standardOutputTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var standardErrorTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var timeoutSource = new CancellationTokenSource(ProbeTimeout);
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
            await Task.WhenAll(standardOutputTask, standardErrorTask);
            throw;
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested)
        {
            StopProcess(process);
            await Task.WhenAll(standardOutputTask, standardErrorTask);
            return new("—", "État Git non vérifié");
        }

        var standardOutput = await standardOutputTask;
        var standardError = await standardErrorTask;
        if (process.ExitCode != 0)
        {
            var detail = standardError.Trim();
            return new(
                "—",
                string.IsNullOrWhiteSpace(detail) ? "Dépôt Git illisible" : $"Dépôt Git illisible : {detail}");
        }

        var branch = standardOutput.Trim();
        return new(
            string.IsNullOrWhiteSpace(branch) || branch == "HEAD" ? "HEAD détachée" : branch,
            "Dépôt Git présent");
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
