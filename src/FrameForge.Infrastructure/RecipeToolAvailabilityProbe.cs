using System.Diagnostics;
using System.ComponentModel;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public static partial class RecipeToolAvailabilityProbe
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    public static async Task<IReadOnlyDictionary<RecipeTool, RecipeToolCheckResult>> CheckAsync(
        IEnumerable<PlannedTool> tools,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tools);
        cancellationToken.ThrowIfCancellationRequested();
        var toolKinds = tools.Select(tool => tool.Tool).Distinct().ToArray();
        var checks = await Task.WhenAll(toolKinds.Select(async tool =>
            new KeyValuePair<RecipeTool, RecipeToolCheckResult>(
                tool,
                await CheckToolAsync(tool, cancellationToken))));

        return checks.ToDictionary(check => check.Key, check => check.Value);
    }

    private static async Task<RecipeToolCheckResult> CheckToolAsync(
        RecipeTool tool,
        CancellationToken cancellationToken)
    {
        var (executable, arguments) = tool switch
        {
            RecipeTool.Dotnet => ("dotnet", new[] { "--list-sdks" }),
            RecipeTool.Npm => ("npm", new[] { "--version" }),
            RecipeTool.Git => ("git", new[] { "--version" }),
            RecipeTool.Node => ("node", new[] { "--version" }),
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };

        ProcessCommand command;
        try
        {
            command = ProcessCommandResolver.Resolve(executable, arguments);
        }
        catch (Exception exception) when (
            exception is FileNotFoundException
                or DirectoryNotFoundException
                or ArgumentException
                or InvalidOperationException)
        {
            return new RecipeToolCheckResult(
                Array.Empty<string>(),
                $"Outil introuvable ou impossible à résoudre : {exception.Message}",
                exception is FileNotFoundException or DirectoryNotFoundException);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = command.Executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        ChildProcessEnvironment.Apply(startInfo);
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new RecipeToolCheckResult(
                    Array.Empty<string>(),
                    $"Impossible de démarrer « {executable} ».");
            }
        }
        catch (Exception exception) when (
            exception is Win32Exception
                or FileNotFoundException
                or UnauthorizedAccessException
                or InvalidOperationException)
        {
            return new RecipeToolCheckResult(
                Array.Empty<string>(),
                $"Impossible de démarrer « {executable} » : exécutable introuvable ou non exécutable.",
                IsExecutableMissing(exception));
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
            return new RecipeToolCheckResult(
                Array.Empty<string>(),
                $"La vérification de « {executable} » a dépassé {ProbeTimeout.TotalSeconds:0} secondes.");
        }

        var standardOutput = await standardOutputTask;
        var standardError = await standardErrorTask;
        if (process.ExitCode != 0)
        {
            var details = string.IsNullOrWhiteSpace(standardError)
                ? $"Le processus « {executable} » s'est terminé avec le code {process.ExitCode}."
                : standardError.Trim();
            return new RecipeToolCheckResult(Array.Empty<string>(), details);
        }

        var versions = ParseVersions(standardOutput);
        return versions.Count > 0
            ? new RecipeToolCheckResult(versions)
            : new RecipeToolCheckResult(
                Array.Empty<string>(),
                $"La sortie de « {executable} » ne contient aucune version reconnue.");
    }

    private static IReadOnlyList<string> ParseVersions(string output)
    {
        var versions = new List<string>();
        foreach (Match match in VersionPattern().Matches(output))
        {
            var value = match.Groups[1].Value;
            if (Version.TryParse(value, out _) && !versions.Contains(value, StringComparer.Ordinal))
            {
                versions.Add(value);
            }
        }

        return Array.AsReadOnly(versions.ToArray());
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

    private static bool IsExecutableMissing(Exception exception) =>
        exception is FileNotFoundException
            or DirectoryNotFoundException
            || exception is Win32Exception win32Exception
                && win32Exception.NativeErrorCode is 2 or 3;

    [GeneratedRegex(@"(?<!\d)v?(\d+\.\d+(?:\.\d+)?)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
