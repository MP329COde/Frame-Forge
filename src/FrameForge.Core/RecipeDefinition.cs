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
    IReadOnlyList<RecipeStep> Steps);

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
public abstract record RecipeGenerator;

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

public sealed record SetStructuredValueRecipeStep(
    string FilePath,
    RecipeFileFormat Format,
    string Key,
    string Value) : RecipeStep;

public sealed record AddPackageReferenceRecipeStep(
    RecipePackageManager Manager,
    string PackageId,
    string Version) : RecipeStep;

public sealed record InitializeGitRecipeStep() : RecipeStep;
