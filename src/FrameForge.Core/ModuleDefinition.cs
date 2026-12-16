namespace FrameForge.Core;

public enum ModuleOperationKind
{
    AddPackageReference,
    AddDevPackageReference,
    SetConfigurationValue,
    CreateFile
}

public sealed record ModuleOperation(
    ModuleOperationKind Kind,
    string Target,
    string Value);

public sealed record ModuleDefinition(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> SupportedFrameworkIds,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> ConflictsWith,
    IReadOnlyList<ModuleOperation> Operations,
    int SchemaVersion = ModuleLoader.CurrentSchemaVersion);
