namespace FrameForge.Infrastructure;

public sealed class ProjectGenerationException : Exception
{
    public ProjectGenerationException(string message, int? exitCode, string standardOutput, string standardError)
        : base(message)
    {
        ExitCode = exitCode;
        StandardOutput = standardOutput;
        StandardError = standardError;
    }

    public ProjectGenerationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public int? ExitCode { get; }

    public string? StandardOutput { get; }

    public string? StandardError { get; }
}
