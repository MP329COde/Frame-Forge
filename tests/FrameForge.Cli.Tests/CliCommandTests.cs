using System.Diagnostics;
using System.Text.Json;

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

    [Fact]
    public async Task FastApiGenerationCreatesItsFilesWithoutNodeOrDotnetInstructions()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"cli-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var result = await RunCliAsync(
                ["new", "CliApi", "--template", "fastapi", "--dir", root, "--yes", "--non-interactive"],
                Path.Combine(root, "profile"));

            Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
            Assert.True(File.Exists(Path.Combine(root, "CliApi", "app", "main.py")));
            using var manifest = JsonDocument.Parse(
                await File.ReadAllTextAsync(Path.Combine(root, "CliApi", "frameforge.json")));
            Assert.Equal("fastapi", manifest.RootElement.GetProperty("templateId").GetString());
            Assert.DoesNotContain("dotnet restore", result.StandardOutput, StringComparison.Ordinal);
            Assert.DoesNotContain("npm install", result.StandardOutput, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static Task<CliResult> RunCliAsync(params string[] arguments) => RunCliAsync(arguments, null);

    private static async Task<CliResult> RunCliAsync(string[] arguments, string? profileDirectory)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        if (profileDirectory is not null)
        {
            Directory.CreateDirectory(profileDirectory);
            foreach (var variable in new[] { "HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "XDG_DATA_HOME", "XDG_CONFIG_HOME", "DOTNET_CLI_HOME" })
            {
                startInfo.Environment[variable] = profileDirectory;
            }
        }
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
