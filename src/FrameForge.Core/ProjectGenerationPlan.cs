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
    private static readonly Lazy<RecipeCatalog> EmbeddedRecipes = new(RecipeCatalog.LoadEmbedded);

    public static ProjectGenerationPlan CreatePlan(string templateId, string projectName, string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateId);
        var recipe = EmbeddedRecipes.Value.FindById(templateId)
            ?? throw new NotSupportedException(
                $"La génération du modèle « {templateId} » n'est pas disponible. Consultez son niveau de support dans le catalogue.");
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
        var (executable, arguments, expectedFiles, requiresNetwork) = recipe.Generator switch
        {
            DotnetTemplateGenerator generator =>
                ("dotnet", new[]
                {
                    "new",
                    generator.TemplateName,
                    "--name",
                    projectName,
                    "--output",
                    stagingPath,
                    "--framework",
                    generator.TargetFramework,
                    "--no-restore"
                }, ReplaceProjectName(generator.ExpectedFiles, projectName), false),
            CreateViteGenerator generator =>
                ("npm", new[]
                {
                    "exec",
                    "--yes",
                    $"--package=create-vite@{generator.PackageVersion}",
                    "--",
                    "create-vite",
                    ".",
                    "--template",
                    generator.TemplateName
                }, Array.AsReadOnly(generator.ExpectedFiles.ToArray()), true),
            _ => throw new NotSupportedException($"Le générateur de « {recipe.Id} » n'est pas pris en charge.")
        };

        return new ProjectGenerationPlan(
            recipe.Id,
            projectName,
            targetPath,
            stagingPath,
            executable,
            Array.AsReadOnly(arguments),
            expectedFiles,
            requiresNetwork);
    }

    private static IReadOnlyList<string> ReplaceProjectName(IReadOnlyList<string> expectedFiles, string projectName) =>
        Array.AsReadOnly(expectedFiles
            .Select(file => file
                .Replace("{projectName}", projectName, StringComparison.Ordinal)
                .Replace('/', Path.DirectorySeparatorChar))
            .ToArray());
}
