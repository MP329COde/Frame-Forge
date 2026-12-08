using System.Text.Json.Serialization;

namespace FrameForge.Core;

public enum RecipeTool
{
    Dotnet,
    Npm,
    Git
}

public sealed record RecipeDefinition(
    int SchemaVersion,
    string Id,
    string Version,
    string FrameworkId,
    string Name,
    FrameworkSupportLevel SupportLevel,
    IReadOnlyList<RecipeTool> RequiredTools,
    IReadOnlyList<RecipeVariable> Variables,
    IReadOnlyList<string> Modules,
    RecipeGenerator Generator,
    IReadOnlyList<RecipeOperation> Operations);

public sealed record RecipeVariable(
    string Id,
    string Description,
    bool Required,
    bool Secret);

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
[JsonDerivedType(typeof(AddPackageReferenceOperation), "add-package-reference")]
[JsonDerivedType(typeof(SetConfigurationValueOperation), "set-configuration-value")]
public abstract record RecipeOperation;

public sealed record AddPackageReferenceOperation(
    string PackageId,
    string Version) : RecipeOperation;

public sealed record SetConfigurationValueOperation(
    string File,
    string Key,
    string Value) : RecipeOperation;
