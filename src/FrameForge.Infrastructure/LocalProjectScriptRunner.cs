using System.Diagnostics;
using System.Text.Json;

namespace FrameForge.Infrastructure;

public sealed record ProjectScriptCommand(
    string Script,
    string ProjectDirectory,
    ProcessCommand ProcessCommand);

public static class LocalProjectScriptResolver
{
    public static ProjectScriptCommand Resolve(string script, string projectDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDirectory);

        var fullProjectDirectory = Path.GetFullPath(projectDirectory);
        if (!Directory.Exists(fullProjectDirectory))
        {
            throw new DirectoryNotFoundException($"Le dossier du projet n’existe pas : {fullProjectDirectory}");
        }

        if ((File.GetAttributes(fullProjectDirectory) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Un projet ne peut pas être un lien symbolique.");
        }

        var projectFiles = Directory.EnumerateFiles(fullProjectDirectory, "*.csproj", SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var packagePath = Path.Combine(fullProjectDirectory, "package.json");
        var hasVite = File.Exists(packagePath) && HasDeclaredViteDependency(packagePath);
        if (projectFiles.Length == 1 && !hasVite)
        {
            var projectFilePath = projectFiles[0];
            if ((File.GetAttributes(projectFilePath) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Le fichier projet ne peut pas être un lien symbolique.");
            }

            var projectFileName = Path.GetFileName(projectFilePath);
            return new ProjectScriptCommand(
                script,
                fullProjectDirectory,
                ProcessCommandResolver.ResolveProjectScript(script, projectFileName));
        }

        if (projectFiles.Length == 0 && hasVite)
        {
            EnsureViteExecutableIsNotLinked(fullProjectDirectory);
            return new ProjectScriptCommand(
                script,
                fullProjectDirectory,
                ProcessCommandResolver.ResolveViteProjectScript(script));
        }

        throw new InvalidDataException(
            "L’exécution requiert un projet .NET avec un fichier .csproj unique ou un projet Vite avec une dépendance déclarée.");
    }

    private static bool HasDeclaredViteDependency(string packagePath)
    {
        if ((File.GetAttributes(packagePath) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Le fichier package.json ne peut pas être un lien symbolique.");
        }

        using var stream = File.OpenRead(packagePath);
        if (stream.Length is <= 0 or > 65_536)
        {
            throw new InvalidDataException("Le fichier package.json est vide ou dépasse la taille maximale.");
        }

        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 16 });
        if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            throw new InvalidDataException("Le fichier package.json doit contenir un objet JSON.");
        }

        return HasViteDependency("dependencies") || HasViteDependency("devDependencies");

        bool HasViteDependency(string sectionName) =>
            document.RootElement.TryGetProperty(sectionName, out var section)
            && section.ValueKind == System.Text.Json.JsonValueKind.Object
            && section.TryGetProperty("vite", out var vite)
            && vite.ValueKind == System.Text.Json.JsonValueKind.String
            && !string.IsNullOrWhiteSpace(vite.GetString());
    }

    private static void EnsureViteExecutableIsNotLinked(string projectDirectory)
    {
        var path = projectDirectory;
        foreach (var segment in new[] { "node_modules", "vite", "bin", "vite.js" })
        {
            path = Path.Combine(path, segment);
            if ((Directory.Exists(path) || File.Exists(path))
                && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Le chemin d’exécution Vite ne peut pas contenir de lien symbolique.");
            }
        }
    }
}

public sealed class LocalProjectScriptRunner
{
    public async Task<int> RunAsync(
        string script,
        string projectDirectory,
        TextWriter standardOutput,
        TextWriter standardError,
        CancellationToken cancellationToken = default)
        => await RunCoreAsync(script, projectDirectory, standardOutput, standardError, false, cancellationToken)
            .ConfigureAwait(false);

    public async Task<int> RunDotnetAsync(
        string script,
        string projectDirectory,
        TextWriter standardOutput,
        TextWriter standardError,
        CancellationToken cancellationToken = default)
        => await RunCoreAsync(script, projectDirectory, standardOutput, standardError, true, cancellationToken)
            .ConfigureAwait(false);

    private static async Task<int> RunCoreAsync(
        string script,
        string projectDirectory,
        TextWriter standardOutput,
        TextWriter standardError,
        bool dotnetOnly,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(standardOutput);
        ArgumentNullException.ThrowIfNull(standardError);
        cancellationToken.ThrowIfCancellationRequested();

        var command = LocalProjectScriptResolver.Resolve(script, projectDirectory);
        var validatedCommand = command.ProcessCommand;
        if (dotnetOnly && Path.GetFileName(validatedCommand.Executable) is not ("dotnet" or "dotnet.exe"))
        {
            throw new InvalidDataException("Ce type de projet n’est pas pris en charge.");
        }
        var startInfo = new ProcessStartInfo
        {
            FileName = validatedCommand.Executable,
            WorkingDirectory = command.ProjectDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        ChildProcessEnvironment.Apply(startInfo);
        foreach (var argument in validatedCommand.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var standardOutputCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var standardErrorCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        process.OutputDataReceived += (_, eventArgs) =>
        {
            if (eventArgs.Data is null)
            {
                standardOutputCompleted.TrySetResult();
            }
            else
            {
                standardOutput.WriteLine(eventArgs.Data);
            }
        };
        process.ErrorDataReceived += (_, eventArgs) =>
        {
            if (eventArgs.Data is null)
            {
                standardErrorCompleted.TrySetResult();
            }
            else
            {
                standardError.WriteLine(eventArgs.Data);
            }
        };

        if (!process.Start())
        {
            throw new InvalidOperationException("Le processus du projet n’a pas pu démarrer.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                }
            }

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAll(standardOutputCompleted.Task, standardErrorCompleted.Task).ConfigureAwait(false);
            throw;
        }

        await Task.WhenAll(standardOutputCompleted.Task, standardErrorCompleted.Task).ConfigureAwait(false);
        return process.ExitCode;
    }
}
