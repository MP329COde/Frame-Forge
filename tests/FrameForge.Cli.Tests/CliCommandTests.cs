using System.Diagnostics;

namespace FrameForge.Cli.Tests;

public sealed class CliCommandTests
{
    private static readonly string CliAssemblyPath = Path.Combine(AppContext.BaseDirectory, "frameforge.dll");

    [Theory]
    [InlineData("bash", "_frameforge_complete")]
    [InlineData("zsh", "#compdef frameforge")]
    [InlineData("fish", "complete -c frameforge")]
    public async Task CompletionWritesTheRequestedShellScript(string shell, string expectedContent)
    {
        var result = await RunCliAsync("completion", shell);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains(expectedContent, result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CompletionRejectsUnsupportedShell()
    {
        var result = await RunCliAsync("completion", "unsupported");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("Shell non pris en charge", result.StandardOutput + result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VersionOptionPrintsTheCliVersion()
    {
        var result = await RunCliAsync("--version");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("0.1.0", result.StandardOutput, StringComparison.Ordinal);
    }

    private static async Task<CliResult> RunCliAsync(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        startInfo.ArgumentList.Add(CliAssemblyPath);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Impossible de démarrer la CLI.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var standardOutputTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var standardErrorTask = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return new CliResult(
            process.ExitCode,
            await standardOutputTask,
            await standardErrorTask);
    }

    private sealed record CliResult(int ExitCode, string StandardOutput, string StandardError);
}
