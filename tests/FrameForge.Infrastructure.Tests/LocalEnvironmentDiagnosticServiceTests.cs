using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalEnvironmentDiagnosticServiceTests
{
    [Fact]
    public async Task DiagnoseAsync_ReportsMissingRecipeRequiredTools()
    {
        var report = await CreateService().DiagnoseAsync();

        Assert.Contains(report.Findings, finding =>
            finding.Kind == LocalDiagnosticFindingKind.MissingRequiredTool
            && finding.Status == LocalDiagnosticFindingStatus.Issue
            && finding.Subject == "Application React et TypeScript — Node.js");
        Assert.Contains(report.Findings, finding =>
            finding.Kind == LocalDiagnosticFindingKind.MissingRequiredTool
            && finding.Status == LocalDiagnosticFindingStatus.Issue
            && finding.Subject == "Application React et TypeScript — npm");
        Assert.True(report.HasIssues);
    }

    [Fact]
    public async Task DiagnoseAsync_ReportsVisibleRecipeVersionIncompatibility()
    {
        var runner = new FakeCommandRunner(
            ("dotnet --list-sdks", Success("10.0.404 [/sdk]")),
            ("dotnet new list avalonia", Success("avalonia.app")),
            ("node --version", Success("v21.0.0")),
            ("npm --version", Success("11.6.1")),
            ("git --version", Success("git version 2.50.1")));

        var report = await CreateService(runner).DiagnoseAsync();

        var finding = Assert.Single(report.Findings, item =>
            item.Kind == LocalDiagnosticFindingKind.IncompatibleToolVersion
            && item.Status == LocalDiagnosticFindingStatus.Issue
            && item.Subject == "Application React et TypeScript — Node.js");
        Assert.Contains("21.0.0", finding.Details);
    }

    [Fact]
    public async Task DiagnoseAsync_ReportsLocalDependencyInventoryGapsWithoutNetworkClaims()
    {
        var projectPath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "DependencyInventory",
            "npm-missing-lock");
        var report = await CreateService().DiagnoseAsync(projectPath);

        Assert.Contains(report.Findings, finding =>
            finding.Kind == LocalDiagnosticFindingKind.DependencyInventoryIssue
            && finding.Status == LocalDiagnosticFindingStatus.Issue
            && finding.Subject == "package-lock.json");
        Assert.Contains(report.Findings, finding =>
            finding.Kind == LocalDiagnosticFindingKind.DependencyFreshness
            && finding.Status == LocalDiagnosticFindingStatus.Unverified
            && finding.Details.Contains("Non vérifiée", StringComparison.Ordinal));
        Assert.Contains(report.Findings, finding =>
            finding.Kind == LocalDiagnosticFindingKind.SecurityAdvisoryCoverage
            && finding.Status == LocalDiagnosticFindingStatus.Unverified
            && finding.Details.Contains("Non vérifiées", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Findings, finding =>
            finding.Kind is LocalDiagnosticFindingKind.DependencyFreshness
                or LocalDiagnosticFindingKind.SecurityAdvisoryCoverage
            && finding.Status == LocalDiagnosticFindingStatus.Issue);
    }

    private static LocalEnvironmentDiagnosticService CreateService(FakeCommandRunner? runner = null) =>
        new(new LocalEnvironmentDoctor(runner ?? new FakeCommandRunner()));

    private static DiagnosticCommandResult Success(string output) => new(true, 0, output, string.Empty, string.Empty);

    private sealed class FakeCommandRunner(params (string Command, DiagnosticCommandResult Result)[] results)
        : ILocalDiagnosticCommandRunner
    {
        private readonly IReadOnlyDictionary<string, DiagnosticCommandResult> responses =
            results.ToDictionary(result => result.Command, result => result.Result, StringComparer.Ordinal);

        public Task<DiagnosticCommandResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = string.Join(' ', new[] { executable }.Concat(arguments));
            return Task.FromResult(responses.TryGetValue(command, out var result)
                ? result
                : new DiagnosticCommandResult(false, null, string.Empty, string.Empty, $"{executable} introuvable"));
        }
    }
}
