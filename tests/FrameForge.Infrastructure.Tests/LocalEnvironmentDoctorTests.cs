using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalEnvironmentDoctorTests
{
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
            ("podman --version", new DiagnosticCommandResult(true, 0, "podman version 5.5.2", string.Empty, string.Empty)));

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
        Assert.Equal(
            [
                "dotnet --list-sdks",
                "dotnet new list avalonia",
                "node --version",
                "npm --version",
                "python3 --version",
                "git --version",
                "docker --version",
                "podman --version"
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
            ("podman --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "podman introuvable")));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.False(diagnostic.HasRequiredTools);
        Assert.DoesNotContain(runner.Commands, command => command == "dotnet new list avalonia");
        Assert.Equal("Impossible à vérifier sans le SDK .NET.", diagnostic.Checks[1].Details);
        Assert.False(diagnostic.Checks[2].Required);
        Assert.False(diagnostic.Checks[3].Required);
        Assert.False(diagnostic.Checks.Single(check => check.Name == "Python").Available);
        Assert.Contains("introuvable", diagnostic.Checks.Single(check => check.Name == "Docker").Details);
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
            ("podman --version", new DiagnosticCommandResult(true, 0, "podman version ???", string.Empty, string.Empty)));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.All(diagnostic.Checks.Where(check => check.Name != "Modèle Avalonia"), check =>
            Assert.False(check.Available));
        Assert.Contains("non reconnue", diagnostic.Checks.Single(check => check.Name == "Node.js").Details);
        Assert.Contains("python failed", diagnostic.Checks.Single(check => check.Name == "Python").Details);
        Assert.Contains("daemon not contacted", diagnostic.Checks.Single(check => check.Name == "Docker").Details);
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

    private sealed class FakeCommandRunner(params (string Command, DiagnosticCommandResult Result)[] results)
        : ILocalDiagnosticCommandRunner
    {
        private readonly IReadOnlyDictionary<string, DiagnosticCommandResult> responses =
            results.ToDictionary(result => result.Command, result => result.Result, StringComparer.Ordinal);
        private readonly List<string> commands = [];

        public IReadOnlyList<string> Commands => commands;

        public Task<DiagnosticCommandResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = string.Join(' ', new[] { executable }.Concat(arguments));
            commands.Add(command);
            return Task.FromResult(responses[command]);
        }
    }
}
