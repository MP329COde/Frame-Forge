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
            ("npm --version", new DiagnosticCommandResult(true, 0, "11.6.1", string.Empty, string.Empty)));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.True(diagnostic.HasRequiredTools);
        Assert.Collection(
            diagnostic.Checks,
            check =>
            {
                Assert.Equal(".NET SDK 10", check.Name);
                Assert.True(check.Available);
                Assert.True(check.Required);
                Assert.Contains("10.0.404", check.Details);
                Assert.DoesNotContain("11.0.100", check.Details);
            },
            check =>
            {
                Assert.Equal("Modèle Avalonia", check.Name);
                Assert.True(check.Available);
                Assert.True(check.Required);
            },
            check =>
            {
                Assert.Equal("Node.js", check.Name);
                Assert.True(check.Available);
                Assert.False(check.Required);
            },
            check =>
            {
                Assert.Equal("npm", check.Name);
                Assert.True(check.Available);
                Assert.False(check.Required);
            });
    }

    [Fact]
    public async Task CheckAsync_ReportsMissingSdkAndSkipsAvaloniaProbeWhenDotnetCannotStart()
    {
        var runner = new FakeCommandRunner(
            ("dotnet --list-sdks", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "dotnet introuvable")),
            ("node --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "node introuvable")),
            ("npm --version", new DiagnosticCommandResult(false, null, string.Empty, string.Empty, "npm introuvable")));

        var diagnostic = await new LocalEnvironmentDoctor(runner).CheckAsync();

        Assert.False(diagnostic.HasRequiredTools);
        Assert.DoesNotContain(runner.Commands, command => command == "dotnet new list avalonia");
        Assert.Equal("Impossible à vérifier sans le SDK .NET.", diagnostic.Checks[1].Details);
        Assert.False(diagnostic.Checks[2].Required);
        Assert.False(diagnostic.Checks[3].Required);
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
