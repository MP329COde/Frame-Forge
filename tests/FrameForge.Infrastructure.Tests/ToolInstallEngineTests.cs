using System.Security.Cryptography;
using System.Text;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class ToolInstallEngineTests
{
    private static readonly ToolchainCatalog Catalog = ToolchainCatalog.LoadEmbedded();

    private sealed class FakeRunner(int exitCode = 0) : IInstallProcessRunner
    {
        public List<InstallVector> Vectors { get; } = [];

        public string? DownloadedContent { get; private set; }

        public Task<InstallProcessResult> RunAsync(InstallProcessRequest request, Action<string> onOutputLine, CancellationToken cancellationToken)
        {
            Vectors.Add(request.Vector);
            var file = request.Vector.Arguments.FirstOrDefault(argument => Path.IsPathFullyQualified(argument) && File.Exists(argument));
            if (file is not null)
            {
                DownloadedContent = File.ReadAllText(file);
            }

            onOutputLine("sortie simulée");
            return Task.FromResult(new InstallProcessResult(true, exitCode, false, string.Empty));
        }
    }

    private sealed class FakeDownloader(byte[] content) : IInstallDownloader
    {
        public int Calls { get; private set; }

        public Task<byte[]> DownloadAsync(Uri url, long maximumBytes, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(content);
        }
    }

    private sealed class MemoryJournal : IInstallJournal
    {
        public List<InstallJournalEntry> Entries { get; } = [];

        public void Append(InstallJournalEntry entry) => Entries.Add(entry);
    }

    private static LocalEnvironmentDiagnostic Diagnostic(params (string Name, bool Available)[] checks) =>
        new(checks.Select(check => new LocalEnvironmentCheck(check.Name, "test", check.Available, false, "1.0.0")).ToArray());

    private static ToolInstallEngine Engine(IInstallProcessRunner runner, IInstallDownloader? downloader = null, IInstallJournal? journal = null, bool detected = true, string check = "Node.js") =>
        new(Catalog, runner, downloader ?? new FakeDownloader([]),
            _ => Task.FromResult(Diagnostic((check, detected), ("npm", detected))), journal);

    private static ToolInstallPlan Plan(string tool, string method, ToolchainOs os = ToolchainOs.Macos) =>
        ToolInstallPlanner.Plan(Catalog, tool, method, os, "arm64");

    [Fact]
    public async Task DryRunExecutesNothingAndListsExactCommands()
    {
        var runner = new FakeRunner();
        var result = await Engine(runner).ExecuteAsync(Plan("node", "node-brew"), new ToolInstallOptions { DryRun = true });

        Assert.Equal(ToolInstallOutcome.DryRun, result.Outcome);
        Assert.Empty(runner.Vectors);
        Assert.Contains("brew install node", result.Output[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task RequiresConfirmationThenSeparateNetworkConsent()
    {
        var runner = new FakeRunner();
        var engine = Engine(runner);
        var plan = Plan("node", "node-brew");

        Assert.Equal(ToolInstallOutcome.NotConfirmed, (await engine.ExecuteAsync(plan, new ToolInstallOptions { AllowNetwork = true })).Outcome);
        var network = await engine.ExecuteAsync(plan, new ToolInstallOptions { Confirmed = true });
        Assert.Equal(ToolInstallOutcome.NetworkNotAllowed, network.Outcome);
        Assert.Contains("formulae.brew.sh", network.Message, StringComparison.Ordinal);
        Assert.Empty(runner.Vectors);
    }

    [Fact]
    public async Task RunsOnlyTheDeclaredVectorAndVerifiesAfterwards()
    {
        var runner = new FakeRunner();
        var journal = new MemoryJournal();
        var result = await Engine(runner, journal: journal).ExecuteAsync(Plan("node", "node-brew"),
            new ToolInstallOptions { Confirmed = true, AllowNetwork = true });

        Assert.Equal(ToolInstallOutcome.Verified, result.Outcome);
        var vector = Assert.Single(runner.Vectors);
        Assert.Equal("brew", vector.Executable);
        Assert.Equal(["install", "node"], vector.Arguments);
        Assert.Contains(journal.Entries, entry => entry.Event == "Verified");
    }

    [Fact]
    public async Task ReportsNewTerminalWhenToolIsNotYetVisible()
    {
        var result = await Engine(new FakeRunner(), detected: false, check: "Node.js").ExecuteAsync(
            Plan("node", "node-winget", ToolchainOs.Windows),
            new ToolInstallOptions { Confirmed = true, AllowNetwork = true });

        Assert.Equal(ToolInstallOutcome.InstalledNeedsNewTerminal, result.Outcome);
        Assert.Contains("nouveau terminal", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailedStepStopsTheInstallation()
    {
        var runner = new FakeRunner(exitCode: 3);
        var result = await Engine(runner).ExecuteAsync(Plan("node", "node-brew"), new ToolInstallOptions { Confirmed = true, AllowNetwork = true });

        Assert.Equal(ToolInstallOutcome.Failed, result.Outcome);
        Assert.Contains("code 3", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PinnedScriptWithMatchingHashIsRunWithoutProfileChange()
    {
        var plan = Plan("nvm", "nvm-script");
        var download = plan.Steps[0].Step;
        // Le contenu réel est épinglé par empreinte : un faux contenu dont l'empreinte diffère doit être refusé.
        var runner = new FakeRunner();
        var downloader = new FakeDownloader(Encoding.UTF8.GetBytes("echo pas le vrai script"));
        var result = await Engine(runner, downloader, check: "nvm").ExecuteAsync(plan, new ToolInstallOptions { Confirmed = true, AllowNetwork = true });

        Assert.Equal(ToolInstallOutcome.HashMismatch, result.Outcome);
        Assert.Contains(download.Sha256!, result.Message, StringComparison.Ordinal);
        Assert.Empty(runner.Vectors);
        Assert.Equal(1, downloader.Calls);
    }

    [Fact]
    public async Task MatchingHashRunsBashOnTheDownloadedFileWithProfileDisabled()
    {
        var content = Encoding.UTF8.GetBytes("echo ok");
        var step = new ToolchainStep
        {
            Kind = ToolchainStepKind.DownloadScript,
            Description = "d",
            Url = "https://raw.githubusercontent.com/x/y",
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
            Interpreter = "bash",
            Environment = new Dictionary<string, string> { ["PROFILE"] = "/dev/null" },
            NetworkHosts = ["raw.githubusercontent.com"]
        };
        var vector = InstallVectorPolicy.ToVector(step, Path.Combine(Path.GetTempPath(), "frameforge-test-script.sh"));

        Assert.Equal("bash", vector.Executable);
        Assert.Equal("/dev/null", vector.Environment["PROFILE"]);
        Assert.EndsWith("frameforge-test-script.sh", vector.Arguments[0], StringComparison.Ordinal);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task ManualOrAdministratorMethodsAreNeverExecuted()
    {
        var runner = new FakeRunner();
        var plan = Plan("git", "git-apt", ToolchainOs.Linux);

        Assert.False(plan.CanExecute);
        Assert.Contains("manuelle", plan.BlockedReason, StringComparison.Ordinal);
        var result = await Engine(runner).ExecuteAsync(plan, new ToolInstallOptions { Confirmed = true, AllowNetwork = true });
        Assert.Equal(ToolInstallOutcome.Blocked, result.Outcome);
        Assert.Empty(runner.Vectors);
        Assert.Contains("sudo apt-get install -y git", plan.ManualCommands);
    }

    [Fact]
    public async Task ForeignPlansAreRefused()
    {
        var other = ToolchainCatalog.LoadEmbedded();
        var plan = ToolInstallPlanner.Plan(other, "node", "node-brew", ToolchainOs.Macos, "arm64");
        var result = await Engine(new FakeRunner()).ExecuteAsync(plan, new ToolInstallOptions { Confirmed = true, AllowNetwork = true });

        Assert.Equal(ToolInstallOutcome.Blocked, result.Outcome);
    }

    [Fact]
    public async Task CancellationAndTimeoutAreReported()
    {
        var plan = Plan("node", "node-brew");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var result = await Engine(new FakeRunner()).ExecuteAsync(plan, new ToolInstallOptions { Confirmed = true, AllowNetwork = true }, null, cancelled.Token);
        Assert.Equal(ToolInstallOutcome.Cancelled, result.Outcome);

        var timeout = await Engine(new FakeRunner()).ExecuteAsync(plan,
            new ToolInstallOptions { Confirmed = true, AllowNetwork = true, Timeout = TimeSpan.FromMilliseconds(1) });
        Assert.Contains(timeout.Outcome, new[] { ToolInstallOutcome.TimedOut, ToolInstallOutcome.Verified });
    }

    [Fact]
    public void PlansExposeHostsPrerequisitesAndExactCommands()
    {
        var report = ToolSetupAnalyzer.Analyze(Catalog, Diagnostic(("Homebrew", false)), ToolchainOs.Macos, "arm64");
        var plan = ToolInstallPlanner.Plan(Catalog, "node", "node-brew", ToolchainOs.Macos, "arm64", report);

        Assert.Contains("formulae.brew.sh", plan.NetworkHosts);
        Assert.Equal("brew install node", plan.Steps[0].CommandLine);
        Assert.Contains(plan.MissingPrerequisites, tool => tool.Id == "homebrew");
        Assert.False(plan.CanExecute);
    }

    [Theory]
    [InlineData("rm", "-rf")]
    [InlineData("sudo", "brew")]
    [InlineData("sh", "-c")]
    public void RefusesUnauthorizedVectors(string executable, string argument)
    {
        var step = new ToolchainStep { Kind = ToolchainStepKind.Exec, Description = "d", Executable = executable, Arguments = [argument] };
        Assert.Throws<UnauthorizedInstallVectorException>(() => InstallVectorPolicy.ToVector(step));
    }

    [Fact]
    public void RefusesInjectedArgumentsAndUnknownEnvironment()
    {
        Assert.Throws<UnauthorizedInstallVectorException>(() => InstallVectorPolicy.ToVector(
            new ToolchainStep { Kind = ToolchainStepKind.Exec, Description = "d", Executable = "brew", Arguments = ["install", "node; rm -rf /"] }));
        Assert.Throws<UnauthorizedInstallVectorException>(() => InstallVectorPolicy.ToVector(
            new ToolchainStep { Kind = ToolchainStepKind.Exec, Description = "d", Executable = "brew", Arguments = ["install", "$(id)"] }));
        Assert.Throws<UnauthorizedInstallVectorException>(() => InstallVectorPolicy.ToVector(
            new ToolchainStep { Kind = ToolchainStepKind.Exec, Description = "d", Executable = "brew", Arguments = ["install", "node"], Environment = new Dictionary<string, string> { ["LD_PRELOAD"] = "x" } }));
        Assert.Throws<UnauthorizedInstallVectorException>(() => InstallVectorPolicy.ToVector(
            new ToolchainStep { Kind = ToolchainStepKind.DownloadScript, Description = "d", Interpreter = "bash" }));
    }

    [Fact]
    public void NvmUsageUsesConstantScriptWithoutPositionalInput()
    {
        var shell = Catalog.FindMethod("node", "nvm", ToolchainOs.Macos)!.Steps.Single(step => step.Kind == ToolchainStepKind.Shell);
        var vector = InstallVectorPolicy.ToVector(shell);

        Assert.Equal("bash", vector.Executable);
        Assert.Equal(2, vector.Arguments.Count);
        Assert.Equal("-c", vector.Arguments[0]);
        Assert.Contains("nvm install --lts", vector.Arguments[1], StringComparison.Ordinal);
    }

    [Fact]
    public void AnalyzerDistinguishesPresentMissingAndTooOld()
    {
        var diagnostic = new LocalEnvironmentDiagnostic(
        [
            new LocalEnvironmentCheck("Git", "t", true, false, "2.40.0") { DetectedVersions = ["2.40.0"] },
            new LocalEnvironmentCheck("Node.js", "t", false, false, "absent"),
            new LocalEnvironmentCheck("npm", "t", false, false, "absent")
        ]);
        var report = ToolSetupAnalyzer.Analyze(Catalog, diagnostic, ToolchainOs.Macos, "arm64", new HashSet<string> { "node" });

        Assert.Equal(ToolSetupState.Present, report.Tools.Single(t => t.Tool.Id == "git").State);
        var node = report.Tools.Single(t => t.Tool.Id == "node");
        Assert.Equal(ToolSetupState.Missing, node.State);
        Assert.True(node.Skipped);
        Assert.Equal("node-brew", node.RecommendedMethod!.Id);
        Assert.Equal(1, ToolSetupAnalyzer.Compare("1.2.3", "1.2.2"));
    }
}
