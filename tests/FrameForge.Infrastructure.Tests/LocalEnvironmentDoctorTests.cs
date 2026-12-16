using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalEnvironmentDoctorTests
{
    [Fact]
    public async Task CheckAsync_InventoriesNvmReadOnlyWithoutLaunchingAProcess()
    {
        var root = Path.Combine(Path.GetTempPath(), "frameforge-nvm-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "versions", "node", "v22.11.0"));
            Directory.CreateDirectory(Path.Combine(root, "versions", "node", "v20.18.1"));
            Directory.CreateDirectory(Path.Combine(root, "versions", "node", "not-a-version"));
            File.WriteAllText(Path.Combine(root, "nvm.sh"), "# nvm");
            var runner = new FakeCommandRunner();

            var diagnostic = await new LocalEnvironmentDoctor(runner, () => root).CheckAsync();

            var nvm = Assert.Single(diagnostic.Checks, check => check.Name == "nvm");
            Assert.True(nvm.Available);
            Assert.Equal(["22.11.0", "20.18.1"], nvm.DetectedVersions);
            Assert.DoesNotContain(runner.Commands, command => command.StartsWith("nvm", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CheckAsync_ReportsMissingNvmWithoutFailing()
    {
        var diagnostic = await new LocalEnvironmentDoctor(new FakeCommandRunner(), () => null).CheckAsync();

        var nvm = Assert.Single(diagnostic.Checks, check => check.Name == "nvm");
        Assert.False(nvm.Available);
    }

    [Fact]
    public async Task CheckAsync_ReportsRequiredAndOptionalPrerequisites()
    {
        var runner = new FakeCommandRunner(
            ("dotnet --list-sdks", new DiagnosticCommandResult(true, 0, "10.0.404 [/sdk]\n11.0.100 [/sdk]", string.Empty, string.Empty)),
            ("dotnet new list avalonia", new DiagnosticCommandResult(true, 0, "avalonia.app", string.Empty, string.Empty)),
            ("node --version", new DiagnosticCommandResult(true, 0, "v24.21.0", string.Empty, string.Empty)),
            ("npm --version", new DiagnosticCommandResult(true, 0, "11.6.1", string.Empty, string.Empty)),
            ("python3 --version", new DiagnosticCommandResult(true, 0, "Python 3.14.0rc1", string.Empty, string.Empty)),
            ("git --version", new DiagnosticCommandResult(true, 0, "git version 2.50.1.windows.1", string.Empty, string.Empty)),
            ("docker --version", new DiagnosticCommandResult(true, 0, "Docker version 28.3.3, build abc123", string.Empty, string.Empty)),
            ("podman --version", new DiagnosticCommandResult(true, 0, "podman version 5.5.2", string.Empty, string.Empty)),
            ("yarn --version", new DiagnosticCommandResult(true, 0, "4.13.0", string.Empty, string.Empty)),
            ("pnpm --version", new DiagnosticCommandResult(true, 0, "12.14.0", string.Empty, string.Empty)),
            ("corepack --version", new DiagnosticCommandResult(true, 0, "0.36.0", string.Empty, string.Empty)),
            ("brew --version", new DiagnosticCommandResult(true, 0, "Homebrew 7.0.20", string.Empty, string.Empty)),
            ("pip3 --version", new DiagnosticCommandResult(true, 0, "pip 25.3 from /x (python 3.15)", string.Empty, string.Empty)),
            ("go version", new DiagnosticCommandResult(true, 0, "go version go1.26.1 darwin/arm64", string.Empty, string.Empty)),
            ("fnm --version", new DiagnosticCommandResult(true, 0, "fnm 1.38.1", string.Empty, string.Empty)),
            ("fnm list", new DiagnosticCommandResult(true, 0, "* v22.11.0 default\n  v20.18.1", string.Empty, string.Empty)),
            ("uv --version", new DiagnosticCommandResult(true, 0, "uv 0.11.28 (ebf0f43d)", string.Empty, string.Empty)),
            ("uv python list --only-installed --no-python-downloads", new DiagnosticCommandResult(
                true,
                0,
                "cpython-3.13.18-macos-aarch64-none /Users/example/python3.13\ncpython-3.12.16-macos-aarch64-none /usr/bin/python3.12",
                string.Empty,
                string.Empty)),
            ("rustup --version", new DiagnosticCommandResult(true, 0, "rustup 1.29.0 (build)", string.Empty, string.Empty)),
            ("rustup toolchain list", new DiagnosticCommandResult(
                true,
                0,
                "stable-aarch64-apple-darwin (active, default)\n1.85.0-aarch64-apple-darwin\n\u001b[31mforged\u001b[0m",
                string.Empty,
                string.Empty)));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.True(diagnostic.HasRequiredTools);
        AssertCheck(".NET SDK 10", true, true, "10.0.404, 11.0.100");
        AssertCheck("Modèle Avalonia", true, true, "avalonia.app");
        AssertCheck("Node.js", true, false, "24.21.0");
        AssertCheck("npm", true, false, "11.6.1");
        AssertCheck("Python", true, false, "3.14.0rc1");
        AssertCheck("Git", true, false, "2.50.1.windows.1");
        AssertCheck("Docker", true, false, "28.3.3");
        AssertCheck("Podman", true, false, "5.5.2");
        AssertCheck("Yarn", true, false, "4.13.0");
        AssertCheck("pnpm", true, false, "12.14.0");
        AssertCheck("Corepack", true, false, "0.36.0");
        AssertCheck("Homebrew", true, false, "7.0.20");
        AssertCheck("pip", true, false, "25.3");
        AssertCheck("Go", true, false, "1.26.1");
        AssertCheck("winget", false, false, "introuvable");
        AssertCheck("fnm", true, false, "22.11.0, 20.18.1");
        Assert.DoesNotContain("active", diagnostic.Checks.Single(check => check.Name == "fnm").Details);
        AssertCheck("uv", true, false, "3.13.18, 3.12.16");
        AssertCheck("rustup", true, false, "stable-aarch64-apple-darwin (active, default)");
        Assert.DoesNotContain("\u001b", diagnostic.Checks.Single(check => check.Name == "rustup").Details, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "/Users/example",
            diagnostic.Checks.Single(check => check.Name == "uv").Details,
            StringComparison.Ordinal);
        Assert.Equal(
            [
                "dotnet --list-sdks",
                "dotnet new list avalonia",
                "node --version",
                "npm --version",
                "python3 --version",
                "git --version",
                "docker --version",
                "podman --version",
                "yarn --version",
                "pnpm --version",
                "corepack --version",
                "bun --version",
                "deno --version",
                "volta --version",
                "brew --version",
                "winget --version",
                "pip --version",
                "pip3 --version",
                "cargo --version",
                "go version",
                "php --version",
                "composer --version",
                "ruby --version",
                "java --version",
                "fnm --version",
                "fnm list",
                "uv --version",
                "uv python list --only-installed --no-python-downloads",
                "rustup --version",
                "rustup toolchain list"
            ],
            runner.Commands);

        void AssertCheck(string name, bool available, bool required, string details)
        {
            var check = Assert.Single(diagnostic.Checks, item => item.Name == name);
            Assert.Equal(available, check.Available);
            Assert.Equal(required, check.Required);
            Assert.Contains(details, check.Details);
        }
    }

    [Fact]
    public async Task CheckAsync_ReportsMissingSdkAndSkipsAvaloniaProbeWhenDotnetCannotStart()
    {
        var runner = new FakeCommandRunner(
            ("dotnet --list-sdks", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "dotnet introuvable")),
            ("node --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "node introuvable")),
            ("npm --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "npm introuvable")),
            ("python3 --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "python3 introuvable")),
            ("python --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "python introuvable")),
            ("git --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "git introuvable")),
            ("docker --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "docker introuvable")),
            ("podman --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "podman introuvable")),
            ("fnm --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "fnm introuvable")),
            ("uv --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "uv introuvable")),
            ("rustup --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "rustup introuvable")));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.False(diagnostic.HasRequiredTools);
        Assert.DoesNotContain(runner.Commands, command => command == "dotnet new list avalonia");
        Assert.Equal("Impossible à vérifier sans le SDK .NET.", diagnostic.Checks[1].Details);
        Assert.False(diagnostic.Checks[2].Required);
        Assert.False(diagnostic.Checks[3].Required);
        Assert.False(diagnostic.Checks.Single(check => check.Name == "Python").Available);
        Assert.Contains("introuvable", diagnostic.Checks.Single(check => check.Name == "Docker").Details);
        Assert.DoesNotContain(runner.Commands, command => command.EndsWith(" list", StringComparison.Ordinal));
        Assert.DoesNotContain(runner.Commands, command => command.Contains("python list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CheckAsync_ReportsNonZeroAndUnrecognizedVersionOutputsAsUnavailable()
    {
        var runner = new FakeCommandRunner(
            ("dotnet --list-sdks", new DiagnosticCommandResult(true, 0, "not a version", string.Empty, string.Empty)),
            ("dotnet new list avalonia", new DiagnosticCommandResult(true, 0, "no templates", string.Empty, string.Empty)),
            ("node --version", new DiagnosticCommandResult(true, 0, "not a version", string.Empty, string.Empty)),
            ("npm --version", new DiagnosticCommandResult(true, 1, string.Empty, "failed", string.Empty)),
            ("python3 --version", new DiagnosticCommandResult(true, 0, "version unknown", string.Empty, string.Empty)),
            ("python --version", new DiagnosticCommandResult(true, 2, string.Empty, "python failed", string.Empty)),
            ("git --version", new DiagnosticCommandResult(true, 0, "git custom", string.Empty, string.Empty)),
            ("docker --version", new DiagnosticCommandResult(true, 1, string.Empty, "daemon not contacted", string.Empty)),
            ("podman --version", new DiagnosticCommandResult(true, 0, "podman version ???", string.Empty, string.Empty)),
            ("fnm --version", new DiagnosticCommandResult(true, 0, "fnm unknown", string.Empty, string.Empty)),
            ("uv --version", new DiagnosticCommandResult(true, 0, "uv ???", string.Empty, string.Empty)),
            ("rustup --version", new DiagnosticCommandResult(true, 0, "rustup unknown", string.Empty, string.Empty)));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.All(diagnostic.Checks.Where(check => check.Name != "Modèle Avalonia"), check =>
            Assert.False(check.Available));
        Assert.Contains("non reconnue", diagnostic.Checks.Single(check => check.Name == "Node.js").Details);
        Assert.Contains("python failed", diagnostic.Checks.Single(check => check.Name == "Python").Details);
        Assert.Contains("daemon not contacted", diagnostic.Checks.Single(check => check.Name == "Docker").Details);
    }

    [Fact]
    public async Task CheckAsync_ReportsInventoryFailureAndUnrecognizedOutput()
    {
        var missing = new DiagnosticCommandResult(false, null, "", "", "introuvable");
        var runner = new FakeCommandRunner(
            ("dotnet --list-sdks", missing),
            ("node --version", missing),
            ("npm --version", missing),
            ("python3 --version", missing),
            ("python --version", missing),
            ("git --version", missing),
            ("docker --version", missing),
            ("podman --version", missing),
            ("fnm --version", new DiagnosticCommandResult(true, 0, "fnm 1.38.1", "", "")),
            ("fnm list", new DiagnosticCommandResult(true, 1, "", "accès refusé", "")),
            ("uv --version", new DiagnosticCommandResult(true, 0, "uv 0.11.28", "", "")),
            ("uv python list --only-installed --no-python-downloads", new DiagnosticCommandResult(true, 0, "format inconnu", "", "")),
            ("rustup --version", new DiagnosticCommandResult(true, 0, "rustup 1.29.0", "", "")),
            ("rustup toolchain list", new DiagnosticCommandResult(true, 0, "no installed toolchains", "", "")));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.Contains("accès refusé", diagnostic.Checks.Single(check => check.Name == "fnm").Details);
        Assert.Contains("sortie non reconnue", diagnostic.Checks.Single(check => check.Name == "uv").Details);
        Assert.EndsWith(" : aucune", diagnostic.Checks.Single(check => check.Name == "rustup").Details);
    }

    [Fact]
    public void CreateFixPlan_OffersOnlyTheAvaloniaTemplateInstaller()
    {
        var doctor = new LocalEnvironmentDoctor(new FakeCommandRunner());
        var diagnostic = new LocalEnvironmentDiagnostic(
        [
            new LocalEnvironmentCheck(".NET SDK 10", "Recettes .NET", true, true, "Disponible."),
            new LocalEnvironmentCheck("Modèle Avalonia", "Recette Avalonia", false, true, "Manquant."),
            new LocalEnvironmentCheck("Node.js", "Recette React", false, false, "Manquant."),
            new LocalEnvironmentCheck("npm", "Recette React", false, false, "Manquant.")
        ]);

        var plan = doctor.CreateFixPlan(diagnostic);

        var fix = Assert.Single(plan.Fixes);
        Assert.Equal("dotnet", fix.Executable);
        Assert.Equal(["new", "install", "Avalonia.Templates"], fix.Arguments);
        Assert.True(fix.RequiresNetwork);
        Assert.Single(plan.ManualActions);
        Assert.Contains("Node.js", plan.ManualActions[0]);
    }

    [Fact]
    public async Task ApplyFixesAsync_UsesTheDeclaredCommandVector()
    {
        var runner = new FakeCommandRunner(
            ("dotnet new install Avalonia.Templates", new DiagnosticCommandResult(true, 0, "Installed.", string.Empty, string.Empty)));
        var doctor = new LocalEnvironmentDoctor(runner);
        var diagnostic = new LocalEnvironmentDiagnostic(
        [
            new LocalEnvironmentCheck(".NET SDK 10", "Recettes .NET", true, true, "Disponible."),
            new LocalEnvironmentCheck("Modèle Avalonia", "Recette Avalonia", false, true, "Manquant."),
            new LocalEnvironmentCheck("Node.js", "Recette React", true, false, "Disponible."),
            new LocalEnvironmentCheck("npm", "Recette React", true, false, "Disponible.")
        ]);

        var result = Assert.Single(await doctor.ApplyFixesAsync(diagnostic));

        Assert.True(result.Succeeded);
        Assert.Equal(["dotnet new install Avalonia.Templates"], runner.Commands);
    }

    [Fact]
    public async Task ApplyFixAsync_ExecutesTheDeclaredFixAsSeparateCommandArguments()
    {
        var runner = new FakeCommandRunner(
            ("dotnet new install Avalonia.Templates", new DiagnosticCommandResult(true, 0, "Installed.", "", "")));
        var doctor = new LocalEnvironmentDoctor(runner);
        var diagnostic = new LocalEnvironmentDiagnostic(
        [
            new LocalEnvironmentCheck(".NET SDK 10", "", true, true, ""),
            new LocalEnvironmentCheck("Modèle Avalonia", "", false, true, "")
        ]);
        var declared = Assert.Single(doctor.CreateFixPlan(diagnostic).Fixes);
        var selected = declared with { Arguments = declared.Arguments.ToArray() };

        var result = await doctor.ApplyFixAsync(diagnostic, selected);

        Assert.True(result.Succeeded);
        Assert.Equal(declared.Name, result.Name);
        var command = Assert.Single(runner.CommandVectors);
        Assert.Equal("dotnet", command.Executable);
        Assert.Equal(["new", "install", "Avalonia.Templates"], command.Arguments);
        Assert.NotSame(selected.Arguments, command.Arguments);
    }

    [Fact]
    public async Task ApplyFixAsync_RejectsInventedAlteredOrUndeclaredFixesWithoutRunning()
    {
        var runner = new FakeCommandRunner();
        var doctor = new LocalEnvironmentDoctor(runner);
        var diagnostic = new LocalEnvironmentDiagnostic(
        [
            new LocalEnvironmentCheck(".NET SDK 10", "", true, true, ""),
            new LocalEnvironmentCheck("Modèle Avalonia", "", false, true, "")
        ]);
        var declared = Assert.Single(doctor.CreateFixPlan(diagnostic).Fixes);
        var invalidFixes = new[]
        {
            declared with { Name = "Invented" },
            declared with { Executable = "other" },
            declared with { Arguments = ["new", "install", "Other.Template"] },
            declared with { Arguments = ["new", "install", "Avalonia.Templates", "--force"] },
            declared with { Details = "Altered details" },
            declared with { RequiresNetwork = false }
        };

        foreach (var fix in invalidFixes)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => doctor.ApplyFixAsync(diagnostic, fix));
        }

        var missingSdk = new LocalEnvironmentDiagnostic(
        [
            new LocalEnvironmentCheck(".NET SDK 10", "", false, true, ""),
            new LocalEnvironmentCheck("Node.js", "", false, false, "")
        ]);
        await Assert.ThrowsAsync<ArgumentException>(() => doctor.ApplyFixAsync(missingSdk, declared));
        Assert.Empty(runner.CommandVectors);
    }

    private sealed class FakeCommandRunner(params (string Command, DiagnosticCommandResult Result)[] results)
        : ILocalDiagnosticCommandRunner
    {
        private readonly IReadOnlyDictionary<string, DiagnosticCommandResult> responses =
            results.ToDictionary(result => result.Command, result => result.Result, StringComparer.Ordinal);
        private readonly List<string> commands = [];
        private readonly List<(string Executable, IReadOnlyList<string> Arguments)> commandVectors = [];

        public IReadOnlyList<string> Commands => commands;
        public IReadOnlyList<(string Executable, IReadOnlyList<string> Arguments)> CommandVectors => commandVectors;

        public Task<DiagnosticCommandResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = string.Join(' ', new[] { executable }.Concat(arguments));
            commands.Add(command);
            commandVectors.Add((executable, arguments));
            return Task.FromResult(responses.TryGetValue(command, out var result)
                ? result
                : new DiagnosticCommandResult(false, null, string.Empty, string.Empty, executable + " introuvable"));
        }
    }
}
