namespace FrameForge.Core;

public sealed record ProjectTemplatePreset(
    int SchemaVersion,
    string Id,
    string Name,
    string RecipeId,
    string RecipeVersion,
    IReadOnlyList<string> ModuleIds)
{
    public const int CurrentSchemaVersion = 1;
}
