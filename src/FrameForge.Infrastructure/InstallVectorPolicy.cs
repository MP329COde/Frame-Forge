using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record InstallVector(string Executable, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment);

/// <summary>
/// Liste blanche des vecteurs de lancement de l'installation : un exécutable et des arguments séparés,
/// jamais une chaîne shell assemblée. Seules les étapes de la matrice sont convertibles.
/// </summary>
public static class InstallVectorPolicy
{
    private static readonly IReadOnlySet<string> Interpreters = new HashSet<string>(StringComparer.Ordinal) { "bash", "powershell" };
    private static readonly char[] Forbidden = ['$', '`', ';', '|', '&', '<', '>', '\n', '\r', '{', '}'];

    public static InstallVector ToVector(ToolchainStep step, string? downloadedFile = null)
    {
        ArgumentNullException.ThrowIfNull(step);
        var environment = step.Environment;
        foreach (var name in environment.Keys)
        {
            if (!ToolchainCatalog.AllowedEnvironmentNames.Contains(name))
            {
                throw new UnauthorizedInstallVectorException($"Variable d'environnement non autorisée : {name}.");
            }
        }

        switch (step.Kind)
        {
            case ToolchainStepKind.Exec:
                if (step.Executable is null || !ToolchainCatalog.AllowedExecutables.Contains(step.Executable))
                {
                    throw new UnauthorizedInstallVectorException($"Exécutable non autorisé : {step.Executable}.");
                }

                RequireSafe(step.Arguments);
                return new InstallVector(step.Executable, step.Arguments, environment);
            case ToolchainStepKind.Shell:
                if (string.IsNullOrWhiteSpace(step.Script) || step.Arguments.Count != 0)
                {
                    throw new UnauthorizedInstallVectorException("Script shell constant invalide.");
                }

                return new InstallVector("bash", ["-c", step.Script], environment);
            case ToolchainStepKind.DownloadScript:
                RequireDownloaded(downloadedFile);
                RequireSafe(step.Arguments);
                if (step.Interpreter is null || !Interpreters.Contains(step.Interpreter))
                {
                    throw new UnauthorizedInstallVectorException("Interpréteur non autorisé.");
                }

                return step.Interpreter == "bash"
                    ? new InstallVector("bash", new[] { downloadedFile! }.Concat(step.Arguments).ToArray(), environment)
                    : new InstallVector("powershell", new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", downloadedFile! }.Concat(step.Arguments).ToArray(), environment);
            case ToolchainStepKind.DownloadBinary:
                RequireDownloaded(downloadedFile);
                RequireSafe(step.Arguments);
                return new InstallVector(downloadedFile!, step.Arguments, environment);
            default:
                throw new UnauthorizedInstallVectorException("Genre d'étape non autorisé.");
        }
    }

    private static void RequireDownloaded(string? file)
    {
        if (string.IsNullOrEmpty(file) || !Path.IsPathFullyQualified(file))
        {
            throw new UnauthorizedInstallVectorException("Le fichier téléchargé et vérifié est requis.");
        }
    }

    private static void RequireSafe(IReadOnlyList<string> arguments)
    {
        foreach (var argument in arguments)
        {
            if (argument is null || argument.Length > 400 || argument.IndexOfAny(Forbidden) >= 0 || argument.Any(char.IsControl))
            {
                throw new UnauthorizedInstallVectorException("Argument non autorisé.");
            }
        }
    }
}

public sealed class UnauthorizedInstallVectorException(string message) : InvalidOperationException(message);
