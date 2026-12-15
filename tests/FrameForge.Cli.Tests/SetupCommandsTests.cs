using System.CommandLine;
using FrameForge.Cli;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Cli.Tests;

public sealed class SetupCommandsTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("frameforge-setup-cli-").FullName;

    public void Dispose() => Directory.Delete(directory, true);

    private sealed class NothingInstalled : ILocalDiagnosticCommandRunner
    {
        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DiagnosticCommandResult(false, null, "", "", "indisponible"));
    }

    private sealed class CountingEngineRunner : IInstallProcessRunner
    {
        public int Calls { get; private set; }

        public Task<InstallProcessResult> RunAsync(InstallProcessRequest request, Action<string> onOutputLine, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new InstallProcessResult(true, 0, false, string.Empty));
        }
    }

    private (SetupCommands.Dependencies Dependencies, CountingEngineRunner Runner) Dependencies()
    {
        var catalog = ToolchainCatalog.LoadEmbedded();
        var doctor = new LocalEnvironmentDoctor(new NothingInstalled());
        var runner = new CountingEngineRunner();
        return (new SetupCommands.Dependencies(
            catalog, RecipeCatalog.LoadEmbedded(), doctor, new ToolSetupChoiceStore(Path.Combine(directory, "choices.json")),
            () => new ToolInstallEngine(catalog, runner, new HttpInstallDownloader(), token => doctor.CheckAsync(token)),
            ToolchainOs.Macos, "arm64", _ => false), runner);
    }

    private static async Task<(int Code, string Out, string Err)> Run(Command command, params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var oldOut = Console.Out;
        var oldErr = Console.Error;
        Console.SetOut(stdout);
        Console.SetError(stderr);
        try
        {
            var code = await command.Parse(args).InvokeAsync();
            return (code, stdout.ToString(), stderr.ToString());
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }
    }

    [Fact]
    public async Task AnalysisIsReadOnlyAndListsMissingToolsWithMethods()
    {
        var (deps, runner) = Dependencies();
        var result = await Run(SetupCommands.Create(deps));

        Assert.Equal(0, result.Code);
        Assert.Contains("Node.js et npm [node] : absent", result.Out, StringComparison.Ordinal);
        Assert.Contains("[Recommandé] node-brew", result.Out, StringComparison.Ordinal);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task JsonAnalysisIsParseableAndIncludesLimitations()
    {
        var (deps, _) = Dependencies();
        var result = await Run(SetupCommands.Create(deps), "--json");

        using var document = System.Text.Json.JsonDocument.Parse(result.Out);
        var node = document.RootElement.GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("id").GetString() == "node");
        Assert.Equal("missing", node.GetProperty("state").GetString());
        Assert.Contains("Sans Node.js et npm", node.GetProperty("limitation").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlanShowsExactCommandsHostsAndUninstall()
    {
        var (deps, _) = Dependencies();
        var result = await Run(SetupCommands.Create(deps), "plan", "node", "--method", "node-brew");

        Assert.Equal(0, result.Code);
        Assert.Contains("brew install node", result.Out, StringComparison.Ordinal);
        Assert.Contains("formulae.brew.sh", result.Out, StringComparison.Ordinal);
        Assert.Contains("brew uninstall node", result.Out, StringComparison.Ordinal);
        Assert.Contains("Prérequis manquant", result.Out, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InstallDryRunExecutesNothingAndRealInstallNeedsConsentAndPrerequisites()
    {
        var (deps, runner) = Dependencies();
        var dry = await Run(SetupCommands.Create(deps), "install", "git", "--method", "git-xcode", "--dry-run");
        Assert.Equal(2, dry.Code);
        Assert.Contains("xcode-select --install", dry.Out, StringComparison.Ordinal);

        var blocked = await Run(SetupCommands.Create(deps), "install", "node", "--method", "node-brew", "--yes", "--allow-network");
        Assert.Equal(2, blocked.Code);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task SkipPersistsExplainsLimitationsAndResetClears()
    {
        var (deps, _) = Dependencies();
        var skip = await Run(SetupCommands.Create(deps), "skip", "node");
        Assert.Equal(0, skip.Code);
        Assert.Contains("Sans Node.js et npm", skip.Out, StringComparison.Ordinal);
        Assert.Contains("node", deps.Choices.Load().SkippedToolIds);

        var list = await Run(SetupCommands.Create(deps));
        Assert.Contains("absent (ignoré)", list.Out, StringComparison.Ordinal);

        await Run(SetupCommands.Create(deps), "reset");
        Assert.Empty(deps.Choices.Load().SkippedToolIds);
        Assert.Equal(2, (await Run(SetupCommands.Create(deps), "skip", "inconnu")).Code);
    }
}
