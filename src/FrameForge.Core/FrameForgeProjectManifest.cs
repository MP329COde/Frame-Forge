namespace FrameForge.Core;

public sealed record FrameForgeProjectManifest(
    int SchemaVersion,
    string TemplateId,
    string RecipeVersion,
    IReadOnlyList<string> Modules,
    IReadOnlyDictionary<string, string> Variables,
    ProjectGenerationOptions? Options = null);
