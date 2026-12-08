namespace FrameForge.Core;

public sealed class ProjectGenerationPlan
{
    internal ProjectGenerationPlan(
        string templateId,
        string projectName,
        string targetPath,
        string stagingPath,
        string executable,
        IReadOnlyList<string> arguments,
        IReadOnlyList<string> expectedFiles,
        bool requiresNetwork)
    {
        TemplateId = templateId;
        ProjectName = projectName;
        TargetPath = targetPath;
        StagingPath = stagingPath;
        Executable = executable;
        Arguments = arguments;
        ExpectedFiles = expectedFiles;
        RequiresNetwork = requiresNetwork;
    }

    public string TemplateId { get; }

    public string ProjectName { get; }

    public string TargetPath { get; }

    public string StagingPath { get; }

    public string Executable { get; }

    public IReadOnlyList<string> Arguments { get; }

    public IReadOnlyList<string> ExpectedFiles { get; }

    public bool RequiresNetwork { get; }
}

public static class ProjectGenerationPlanner
{
    private const string CreateViteVersion = "9.4.0";

    public static ProjectGenerationPlan CreatePlan(string templateId, string projectName, string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateId);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var nameError = ProjectNameValidator.GetValidationError(projectName);
        if (nameError is not null)
        {
            throw new ArgumentException(nameError, nameof(projectName));
        }

        string fullOutputDirectory;
        try
        {
            fullOutputDirectory = Path.GetFullPath(outputDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException("Le dossier de sortie n'est pas un chemin valide.", nameof(outputDirectory), exception);
        }

        var targetPath = Path.GetFullPath(Path.Combine(fullOutputDirectory, projectName));
        var pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!string.Equals(Path.GetDirectoryName(targetPath), fullOutputDirectory, pathComparison))
        {
            throw new ArgumentException("La destination doit être un sous-dossier direct du dossier de sortie.", nameof(outputDirectory));
        }

        var stagingPath = Path.Combine(fullOutputDirectory, $".{projectName}.frameforge-{Guid.NewGuid():N}.tmp");
        var (executable, arguments, expectedFiles, requiresNetwork) = templateId switch
        {
            "asp-net-core" =>
                ("dotnet", new[]
                {
                    "new",
                    "webapi",
                    "--name",
                    projectName,
                    "--output",
                    stagingPath,
                    "--framework",
                    "net10.0",
                    "--no-restore"
                }, new[] { $"{projectName}.csproj", "Program.cs" }, false),
            "avalonia" =>
                ("dotnet", new[]
                {
                    "new",
                    "avalonia.app",
                    "--name",
                    projectName,
                    "--output",
                    stagingPath,
                    "--framework",
                    "net10.0",
                    "--no-restore"
                }, new[] { $"{projectName}.csproj", "Program.cs" }, false),
            "react" =>
                ("npm", new[]
                {
                    "exec",
                    "--yes",
                    $"--package=create-vite@{CreateViteVersion}",
                    "--",
                    "create-vite",
                    ".",
                    "--template",
                    "react-ts"
                }, new[] { "package.json", "index.html", Path.Combine("src", "main.tsx") }, true),
            _ => throw new NotSupportedException(
                $"La génération du modèle « {templateId} » n'est pas disponible. Consultez son niveau de support dans le catalogue.")
        };

        return new ProjectGenerationPlan(
            templateId,
            projectName,
            targetPath,
            stagingPath,
            executable,
            Array.AsReadOnly(arguments),
            Array.AsReadOnly(expectedFiles),
            requiresNetwork);
    }
}
