using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalRuntimeManagerTests
{
    [Theory]
    [InlineData(RuntimeManager.Fnm, RuntimeAction.Install, "22.11.0", "fnm", "install 22.11.0")]
    [InlineData(RuntimeManager.Fnm, RuntimeAction.Update, "22.11.0", "fnm", "install 22.11.0")]
    [InlineData(RuntimeManager.Fnm, RuntimeAction.Uninstall, "22.11.0", "fnm", "uninstall 22.11.0")]
    [InlineData(RuntimeManager.Uv, RuntimeAction.Install, "3.13.2", "uv", "python install 3.13.2")]
    [InlineData(RuntimeManager.Uv, RuntimeAction.Update, "3.13.2", "uv", "python install 3.13.2")]
    [InlineData(RuntimeManager.Rustup, RuntimeAction.Install, "1.85.0-aarch64-apple-darwin", "rustup", "toolchain install 1.85.0-aarch64-apple-darwin --no-self-update")]
    [InlineData(RuntimeManager.Rustup, RuntimeAction.Update, "1.85.0-aarch64-apple-darwin", "rustup", "toolchain install 1.85.0-aarch64-apple-darwin --no-self-update")]
    [InlineData(RuntimeManager.Rustup, RuntimeAction.Uninstall, "1.85.0-aarch64-apple-darwin", "rustup", "toolchain uninstall 1.85.0-aarch64-apple-darwin")]
    public async Task ExecutesOnlyExactVectors(RuntimeManager manager, RuntimeAction action, string version, string executable, string arguments)
    {
        var runner = new FakeRunner
        {
            Responses =
            {
                ["fnm list"] = Success("* v20.1.0 default\n* v22.11.0"),
                ["fnm current"] = Success("v20.1.0"),
                ["node --version"] = Success("v20.1.0"),
                ["rustup toolchain list"] = Success("stable-aarch64-apple-darwin (active, default)\n1.85.0-aarch64-apple-darwin")
            }
        };
        var executor = new FakeRunner();
        var result = await new LocalRuntimeManager(runner, executor).ExecuteAsync(new(manager, action, version));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal($"{executable} {arguments}", Assert.Single(executor.Commands));
    }

    [Theory]
    [InlineData("toolchain install 1.85.0-aarch64-apple-darwin")]
    [InlineData("toolchain install 1.85.0-aarch64-apple-darwin --no-self-update --force")]
    [InlineData("toolchain uninstall 1.85.0-aarch64-apple-darwin --no-self-update")]
    [InlineData("update 1.85.0-aarch64-apple-darwin --no-self-update")]
    [InlineData("self update")]
    public void RejectsUnlistedRustupMutationVectors(string text) =>
        Assert.Throws<ArgumentException>(() => LocalRuntimeManager.ResolveMutationVector("rustup", text.Split(' ')));

    [Fact]
    public void AllowsOnlyRustupInstallWithNoSelfUpdate()
    {
        string[] arguments = ["toolchain", "install", "1.85.0-aarch64-apple-darwin", "--no-self-update"];
        var command = LocalRuntimeManager.ResolveMutationVector("rustup", arguments);
        Assert.Equal(arguments, command.Arguments);
        Assert.Equal("rustup", command.Executable);
    }

    [Theory]
    [InlineData(RuntimeManager.Fnm, "22")]
    [InlineData(RuntimeManager.Fnm, "22.11")]
    [InlineData(RuntimeManager.Fnm, "v22.11.0")]
    [InlineData(RuntimeManager.Fnm, "22.11.0;echo")]
    [InlineData(RuntimeManager.Uv, "latest")]
    [InlineData(RuntimeManager.Uv, "3.013.2")]
    [InlineData(RuntimeManager.Uv, "3.13.2\n--help")]
    [InlineData(RuntimeManager.Rustup, "stable")]
    [InlineData(RuntimeManager.Rustup, "1.85.0")]
    [InlineData(RuntimeManager.Rustup, "1.85.0-../../evil")]
    [InlineData(RuntimeManager.Rustup, "1.85.0-x86_64-unknown-linux-custom")]
    public void RejectsUnpinnedAndUnsafeVersions(RuntimeManager manager, string version)
    {
        Assert.Throws<ArgumentException>(() => LocalRuntimeManager.Resolve(new(manager, RuntimeAction.Install, version)));
    }

    [Fact]
    public void RejectsUnknownEnumValuesAndUvUninstall()
    {
        Assert.Throws<ArgumentException>(() => LocalRuntimeManager.Resolve(new((RuntimeManager)999, RuntimeAction.Install, "1.2.3")));
        Assert.Throws<ArgumentException>(() => LocalRuntimeManager.Resolve(new(RuntimeManager.Fnm, (RuntimeAction)999, "1.2.3")));
        Assert.Throws<InvalidOperationException>(() => LocalRuntimeManager.Resolve(new(RuntimeManager.Uv, RuntimeAction.Uninstall, "3.13.2")));
    }

    [Theory]
    [InlineData("* v22.11.0", "v22.11.0")]
    [InlineData("* v22.11.0 default", "v20.1.0")]
    [InlineData("* v22.11.0 other", "v20.1.0")]
    [InlineData("* v22.11.0\nunexpected output", "v20.1.0")]
    [InlineData("* v22.11.0\n[Sortie tronquée]", "v20.1.0")]
    [InlineData("* v20.1.0", "v20.1.0")]
    [InlineData("* v22.11.0", "unknown")]
    public async Task RejectsUnsafeOrUnknownFnmState(string list, string current)
    {
        var inspector = new FakeRunner { Responses = { ["fnm list"] = Success(list), ["fnm current"] = Success(current), ["node --version"] = Success("v20.1.0") } };
        var executor = new FakeRunner();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new LocalRuntimeManager(inspector, executor).ExecuteAsync(new(RuntimeManager.Fnm, RuntimeAction.Uninstall, "22.11.0")));
        Assert.Empty(executor.Commands);
    }

    [Theory]
    [InlineData("v22.11.0")]
    [InlineData("sortie inconnue")]
    public async Task RejectsFnmRemovalWhenNodeInPathMatchesOrCannotBeEstablished(string nodeVersion)
    {
        var inspector = new FakeRunner
        {
            Responses =
            {
                ["fnm list"] = Success("* v22.11.0"),
                ["fnm current"] = Success("none"),
                ["node --version"] = Success(nodeVersion)
            }
        };
        var executor = new FakeRunner();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new LocalRuntimeManager(inspector, executor).ExecuteAsync(new(RuntimeManager.Fnm, RuntimeAction.Uninstall, "22.11.0")));
        Assert.Empty(executor.Commands);
    }

    [Theory]
    [InlineData("1.85.0-aarch64-apple-darwin (active)")]
    [InlineData("1.85.0-aarch64-apple-darwin (default)")]
    [InlineData("1.85.0-aarch64-apple-darwin (active, default)")]
    [InlineData("1.85.0-aarch64-apple-darwin\n[Sortie tronquée]")]
    [InlineData("1.85.0-aarch64-apple-darwin (unknown marker)")]
    [InlineData("stable-aarch64-apple-darwin")]
    public async Task RejectsUnsafeOrUnknownRustupState(string list)
    {
        var inspector = new FakeRunner { Responses = { ["rustup toolchain list"] = Success(list) } };
        var executor = new FakeRunner();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new LocalRuntimeManager(inspector, executor).ExecuteAsync(new(RuntimeManager.Rustup, RuntimeAction.Uninstall, "1.85.0-aarch64-apple-darwin")));
        Assert.Empty(executor.Commands);
    }

    [Fact]
    public async Task PreservesInspectionErrorAndDoesNotMutate()
    {
        var inspector = new FakeRunner
        {
            Responses = { ["fnm list"] = new DiagnosticCommandResult(true, 5, "", "accès refusé", "") }
        };
        var executor = new FakeRunner();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new LocalRuntimeManager(inspector, executor).ExecuteAsync(new(RuntimeManager.Fnm, RuntimeAction.Uninstall, "22.11.0")));
        Assert.Contains("accès refusé", error.Message);
        Assert.Empty(executor.Commands);
    }

    private static DiagnosticCommandResult Success(string output) => new(true, 0, output, "", "");

    private sealed class FakeRunner : ILocalDiagnosticCommandRunner
    {
        public Dictionary<string, DiagnosticCommandResult> Responses { get; } = new(StringComparer.Ordinal);

        public List<string> Commands { get; } = [];

        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = $"{executable} {string.Join(" ", arguments)}";
            Commands.Add(command);
            return Task.FromResult(Responses.GetValueOrDefault(command, Success("ok")));
        }
    }
}
