namespace FrameForge.Core;

public enum FrameworkSupportLevel
{
    Reference,
    Experimental,
    Verified
}

public sealed record FrameworkDefinition(
    string Id,
    string Name,
    string Language,
    string Category,
    string Description,
    string DocumentationUrl,
    string CreationCommand,
    FrameworkSupportLevel SupportLevel)
{
    public IReadOnlyList<string> UseCases { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Strengths { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Limitations { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Prerequisites { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> AssociatedFrameworkIds { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> RecipeIds { get; init; } = Array.Empty<string>();
}
