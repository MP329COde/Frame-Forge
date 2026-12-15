using System.Text.Json.Serialization;

namespace FrameForge.Core;

public enum RecipeTool
{
    Dotnet,
    Npm,
    Git,
    Node
}

public enum RecipePackageManager
{
    Dotnet,
    Npm
}

public enum RecipeFileFormat
{
    Json,
    Xml,
    Yaml,
    Toml
}

public sealed record RecipeDefinition(
    int SchemaVersion,
    string Id,
    string Version,
    string FrameworkId,
    string Name,
    FrameworkSupportLevel SupportLevel,
    IReadOnlyList<RecipeToolRequirement> RequiredTools,
    IReadOnlyList<RecipeVariable> Variables,
    IReadOnlyList<string> Modules,
    RecipeGenerator Generator,
    IReadOnlyList<RecipeTemplate> Templates,
    IReadOnlyList<RecipeStep> Steps,
    RecipeMetadata? Metadata = null,
    RecipeOptions? Options = null);

public sealed record RecipeOptions(bool AllowInitializeGit, IReadOnlyList<string> Architectures, IReadOnlyList<string> Licenses);

public sealed record ProjectGenerationOptions(
    bool InitializeGit = false,
    string? Architecture = null,
    string? License = null,
    string? CopyrightHolder = null,
    string? CopyrightYear = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<UserPackageRequest>? Packages = null);

/// <summary>Paquet choisi par l'utilisateur ; la version est toujours exacte.</summary>
public sealed record UserPackageRequest(string Id, string Version, bool IsDevelopment = false);

public sealed record RecipeMetadata(string Description, string Language);

public sealed record RecipeToolRequirement(
    RecipeTool Tool,
    IReadOnlyList<RecipeVersionRange> VersionRanges);

public sealed record RecipeVersionRange(
    string? MinimumVersion,
    string? MaximumVersion,
    bool IncludeMinimum,
    bool IncludeMaximum);

public sealed record RecipeVariable(
    string Id,
    string Description,
    bool Required,
    bool Secret);

public sealed record RecipeTemplate(
    string Id,
    IReadOnlyList<RecipeTemplateFile> Files);

public sealed record RecipeTemplateFile(
    string SourcePath,
    string DestinationPath);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DotnetTemplateGenerator), "dotnet-template")]
[JsonDerivedType(typeof(CreateViteGenerator), "create-vite")]
[JsonDerivedType(typeof(DeclarativeFilesGenerator), "declarative-files")]
public abstract record RecipeGenerator;

public sealed record DeclarativeFilesGenerator() : RecipeGenerator;

public sealed record DotnetTemplateGenerator(
    string TemplateName,
    string TargetFramework,
    IReadOnlyList<string> ExpectedFiles) : RecipeGenerator;

public sealed record CreateViteGenerator(
    string PackageVersion,
    string TemplateName,
    IReadOnlyList<string> ExpectedFiles) : RecipeGenerator;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(RunExecutableRecipeStep), "run-executable")]
[JsonDerivedType(typeof(CopyTemplateRecipeStep), "copy-template")]
[JsonDerivedType(typeof(CreateFileRecipeStep), "create-file")]
[JsonDerivedType(typeof(SetStructuredValueRecipeStep), "set-structured-value")]
[JsonDerivedType(typeof(AddPackageReferenceRecipeStep), "add-package-reference")]
[JsonDerivedType(typeof(InitializeGitRecipeStep), "initialize-git")]
public abstract record RecipeStep;

public sealed record RunExecutableRecipeStep(
    RecipeTool Tool,
    IReadOnlyList<string> Arguments,
    int TimeoutSeconds,
    bool RequiresNetwork) : RecipeStep;

public sealed record CopyTemplateRecipeStep(
    string TemplateId,
    string DestinationPath) : RecipeStep;

public sealed record CreateFileRecipeStep(string FilePath, string Content) : RecipeStep;

public sealed record SetStructuredValueRecipeStep(
    string FilePath,
    RecipeFileFormat Format,
    string Key,
    string Value) : RecipeStep;

public sealed record AddPackageReferenceRecipeStep(
    RecipePackageManager Manager,
    string PackageId,
    string Version) : RecipeStep;

public sealed record RecipePackageManagerCommand(
    string Executable,
    IReadOnlyList<string> Arguments);

public static class RecipePackageManagerCommandBuilder
{
    public static RecipePackageManagerCommand Build(
        AddPackageReferenceRecipeStep step,
        string projectName) =>
        Build(step, projectName, isDevelopment: false);

    public static RecipePackageManagerCommand Build(
        AddPackageReferenceRecipeStep step,
        string projectName,
        bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectName);
        if (isDevelopment && step.Manager != RecipePackageManager.Npm)
        {
            throw new ArgumentException("Seul npm distingue les dépendances de développement.", nameof(isDevelopment));
        }

        return step.Manager switch
        {
            RecipePackageManager.Dotnet => new RecipePackageManagerCommand(
                "dotnet",
                Array.AsReadOnly<string>(
                [
                    "add",
                    "package",
                    step.PackageId,
                    "--version",
                    step.Version,
                    "--no-restore",
                    "--project",
                    $"{projectName}.csproj"
                ])),
            RecipePackageManager.Npm => new RecipePackageManagerCommand(
                "npm",
                Array.AsReadOnly<string>(
                [
                    "install",
                    "--prefix",
                    ".",
                    "--workspaces=false",
                    "--package-lock-only",
                    "--save-exact",
                    .. isDevelopment ? new[] { "--save-dev" } : Array.Empty<string>(),
                    "--ignore-scripts",
                    "--no-audit",
                    "--no-fund",
                    $"{step.PackageId}@{step.Version}"
                ])),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step.Manager, "Gestionnaire de paquets inconnu.")
        };
    }
}

public sealed record InitializeGitRecipeStep() : RecipeStep;
