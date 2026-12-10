namespace FrameForge.Infrastructure;

public sealed record RecentProject(
    string ProjectName,
    string TemplateId,
    string ProjectPath,
    DateTimeOffset GeneratedAt);
