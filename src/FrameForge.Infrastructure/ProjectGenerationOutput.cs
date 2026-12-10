namespace FrameForge.Infrastructure;

public enum ProjectGenerationOutputStream
{
    StandardOutput,
    StandardError
}

public sealed record ProjectGenerationOutput(
    ProjectGenerationOutputStream Stream,
    string Text);
