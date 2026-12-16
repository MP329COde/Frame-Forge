using System.Diagnostics;
using System.Text.Json;

namespace FrameForge.Cli.Tests;

public sealed class CliCommandTests
{
    private static readonly string CliAssemblyPath = Path.Combine(AppContext.BaseDirectory, "frameforge.dll");

    [Fact]
    public async Task NewAppliesDeclaredOptionsAndRejectsIncompatibleArchitecture()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"cli-options-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var profile = Path.Combine(root, "profile");
            var result = await RunCliAsync(
                ["new", "CliOptions", "--template", "fastapi", "--dir", root, "--license", "MIT",
                    "--copyright-holder", "Jane Doe", "--copyright-year", "2026", "--init-git", "--yes", "--non-interactive"],
                profile,
                Path.Combine(root, "redirected-git"));
            Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
            Assert.True(Directory.Exists(Path.Combine(root, "CliOptions", ".git")));
            Assert.False(Directory.Exists(Path.Combine(root, "redirected-git")));
            Assert.Contains("Copyright (c) 2026 Jane Doe",
                await File.ReadAllTextAsync(Path.Combine(root, "CliOptions", "LICENSE")), StringComparison.Ordinal);
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "CliOptions", "frameforge.json")));
            Assert.True(manifest.RootElement.GetProperty("options").GetProperty("initializeGit").GetBoolean());
            Assert.Equal("MIT", manifest.RootElement.GetProperty("options").GetProperty("license").GetString());

            var rejected = await RunCliAsync(
                ["new", "Rejected", "--template", "fastapi", "--dir", root, "--architecture", "controllers", "--yes", "--non-interactive"],
                profile);
            Assert.Equal(2, rejected.ExitCode);
            Assert.False(Directory.Exists(Path.Combine(root, "Rejected")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GenerationWithDataDirVariableNeverTouchesRealUserData()
    {
        var realHistory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameForge", "history.db");
        var before = File.Exists(realHistory) ? File.GetLastWriteTimeUtc(realHistory) : (DateTime?)null;
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"cli-isolation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var profile = Path.Combine(root, "profile");
            var result = await RunCliAsync(
                ["new", "Isolated", "--template", "fastapi", "--dir", root, "--yes", "--non-interactive"], profile);
            Assert.True(result.ExitCode == 0, result.StandardOutput + result.StandardError);
            Assert.True(File.Exists(Path.Combine(profile, "data", "history.db")));
            var activity = new FrameForge.Infrastructure.LocalActivityStore(Path.Combine(profile, "data", "activity.db"));
            var page = await activity.LoadPageAsync(FrameForge.Infrastructure.ActivityFilter.All, 0, 10);
            Assert.Equal(
                [FrameForge.Infrastructure.ActivityEventKind.Started, FrameForge.Infrastructure.ActivityEventKind.Completed],
                page.Items.Select(item => item.Kind).Order());
            var after = File.Exists(realHistory) ? File.GetLastWriteTimeUtc(realHistory) : (DateTime?)null;
            Assert.Equal(before, after);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task NewDryRunShowsNuGetPackageAndCommandWithoutCreatingFiles()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"cli-package-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var result = await RunCliAsync(
                ["new", "PkgApi", "--template", "asp-net-core", "--dir", root,
                    "--package", "Humanizer.Core@2.14.1", "--dry-run", "--non-interactive"],
                Path.Combine(root, "profile"));
            var output = result.StandardOutput + result.StandardError;
            Assert.True(result.ExitCode == 0, output);
            Assert.Contains("Humanizer.Core@2.14.1", output, StringComparison.Ordinal);
            Assert.Contains("--no-restore", output, StringComparison.Ordinal);
            Assert.Contains("Paquets choisis par l'utilisateur", Flatten(output).Replace("’", "'"), StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "PkgApi")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task NewDryRunListsNpmPackagesIncludingDevelopmentOnesForReact()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"cli-package-npm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var result = await RunCliAsync(
                ["new", "PkgWeb", "--template", "react", "--dir", root, "--package", "left-pad@1.3.0",
                    "--dev-package", "@storybook/react-vite@11.0.6", "--allow-network", "--dry-run", "--non-interactive"],
                Path.Combine(root, "profile"));
            var output = Flatten(result.StandardOutput + result.StandardError);
            Assert.Contains("left-pad@1.3.0", output, StringComparison.Ordinal);
            Assert.Contains("@storybook/react-vite@11.0.6", output, StringComparison.Ordinal);
            Assert.Contains("--save-dev", output, StringComparison.Ordinal);
            Assert.Contains("--ignore-scripts", output, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "PkgWeb")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("fastapi", "left-pad@1.3.0", "ne prend pas en charge")]
    [InlineData("react", "left-pad", "indiquez une version exacte")]
    [InlineData("react", "left-pad@latest", "version doit être exacte")]
    [InlineData("react", "left-pad@^1.0.0", "version doit être exacte")]
    [InlineData("react", "left-pad@file:../x", "version doit être exacte")]
    [InlineData("react", "git+https://example.com/x.git@1.0.0", "ne peut pas être une URL")]
    [InlineData("asp-net-core", "Humanizer.Core", "indiquez une version exacte")]
    public async Task NewRejectsInvalidOrUnresolvedPackagesBeforeCreatingAnything(string template, string package, string expected)
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"cli-package-bad-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var result = await RunCliAsync(
                ["new", "BadPkg", "--template", template, "--dir", root, "--package", package, "--yes", "--non-interactive"],
                Path.Combine(root, "profile"));
            var output = Flatten(result.StandardOutput + result.StandardError);
            Assert.Equal(2, result.ExitCode);
            Assert.Contains(expected, output, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "BadPkg")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task NewRejectsDevelopmentPackageForNuGetRecipes()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"cli-package-dev-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var result = await RunCliAsync(
                ["new", "BadDev", "--template", "asp-net-core", "--dir", root,
                    "--dev-package", "Humanizer.Core@2.14.1", "--dry-run", "--non-interactive"],
                Path.Combine(root, "profile"));
            Assert.Equal(2, result.ExitCode);
            Assert.Contains("ne concerne que les recettes npm", Flatten(result.StandardOutput + result.StandardError), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CompletionAdvertisesPackageOptions()
    {
        var result = await RunCliAsync("completion", "zsh");
        Assert.Contains("--package --dev-package", result.StandardOutput, StringComparison.Ordinal);
    }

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

    [BashTheory]
    [InlineData("to", "tools")]
    [InlineData("de", "deps")]
    [InlineData("se", "services")]
    [InlineData("in", "instance")]
    public async Task BashCompletionFiltersNewCommandPrefixes(string prefix, string expected)
    {
        var script = await RunCliAsync("completion", "bash");
        Assert.Equal(0, script.ExitCode);
        var startInfo = new ProcessStartInfo("/bin/bash")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.Environment.Remove("BASH_ENV");
        startInfo.Environment.Remove("ENV");
        foreach (var argument in new[]
        {
            "--noprofile", "--norc", "-c",
            "set -e\n" + script.StandardOutput
                + "\nCOMP_WORDS=(frameforge \"$1\"); COMP_CWORD=1; _frameforge_complete; printf '%s\\n' \"${COMPREPLY[@]}\"",
            "completion-test", prefix
        })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        Assert.True(process.ExitCode == 0, await error);
        Assert.Contains(expected, (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task VersionOptionPrintsTheCliVersion()
    {
        var result = await RunCliAsync("--version");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("0.1.0", result.StandardOutput, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("deps", "check")]
    [InlineData("tools", "use")]
    [InlineData("services", "logs")]
    [InlineData("instance", "sync")]
    [InlineData("doctor", "versions")]
    public async Task AdvancedCommandGroupsAreReachableFromTheExecutable(string command, string subcommand)
    {
        var result = await RunCliAsync(command, "--help");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains(subcommand, result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DoctorVersionsRequiresExplicitNetworkConsent()
    {
        var result = await RunCliAsync("doctor", "versions", "--json");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("--allow-network", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("publishedVersion", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InstanceRecipeCommandsAreReachableWithoutSecretStoreAccess()
    {
        var result = await RunCliAsync("instance", "recipes", "--help");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("import", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("generate", result.StandardOutput, StringComparison.Ordinal);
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

    private static string Flatten(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    private static Task<CliResult> RunCliAsync(params string[] arguments) => RunCliAsync(arguments, null);

    private static async Task<CliResult> RunCliAsync(string[] arguments, string? profileDirectory, string? gitDirectory = null)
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
            startInfo.Environment["FRAMEFORGE_DATA_DIR"] = Path.Combine(profileDirectory, "data");
            if (gitDirectory is not null)
            {
                startInfo.Environment["GIT_DIR"] = gitDirectory;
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

    private sealed class BashTheoryAttribute : Xunit.TheoryAttribute
    {
        public BashTheoryAttribute()
        {
            if (OperatingSystem.IsWindows() || !File.Exists("/bin/bash"))
            {
                Skip = "Ce test exécute Bash natif sur macOS/Linux uniquement.";
            }
        }
    }
}
