using System.Diagnostics;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class SourceLinkCompatibilityTests
{
    [Theory]
    [InlineData(false, "minimal")]
    [InlineData(true, "controllers")]
    public async Task GeneratedProjectBuildsNormallyWithoutDisablingGitQueries(bool initializeGit, string architecture)
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"source-link-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
            var plan = ProjectGenerationPlanner.CreatePlan(recipe, "SourceLinkApi", root,
                options: new ProjectGenerationOptions(initializeGit, architecture));
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json")).GenerateAsync(plan);
            Assert.Equal(initializeGit, Directory.Exists(Path.Combine(result.ProjectPath, ".git")));

            var build = await RunDotnetAsync(result.ProjectPath, "build", "-warnaserror");
            Assert.True(build.ExitCode == 0, build.Output);
            var properties = await RunDotnetAsync(result.ProjectPath, "msbuild",
                "-target:InitializeSourceControlInformation",
                "-getProperty:SourceRevisionId,EnableSourceControlManagerQueries,EnableSourceLink,NETCoreSdkVersion");
            Assert.True(properties.ExitCode == 0, properties.Output);
            using var json = JsonDocument.Parse(properties.Output[properties.Output.IndexOf('{')..]);
            var values = json.RootElement.GetProperty("Properties");
            Assert.Equal("true", values.GetProperty("EnableSourceControlManagerQueries").GetString());
            var revision = values.GetProperty("SourceRevisionId").GetString();
            var guarded = values.GetProperty("NETCoreSdkVersion").GetString() == "10.0.404" && revision?.Length == 64;
            Assert.Equal(guarded ? "false" : "true", values.GetProperty("EnableSourceLink").GetString());
            if (guarded)
            {
                Assert.Contains("SourceLink est désactivé", build.Output, StringComparison.Ordinal);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task<(int ExitCode, string Output)> RunDotnetAsync(string workingDirectory, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };
        // Sous Windows, la sortie redirigée suit sinon la page de code OEM et abîme les accents.
        startInfo.Environment["DOTNET_CLI_FORCE_UTF8_ENCODING"] = "true";
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdout + await stderr);
    }
}
