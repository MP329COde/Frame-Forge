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
    FrameworkSupportLevel SupportLevel);
