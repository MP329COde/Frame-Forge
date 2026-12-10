using FrameForge.Cli;
using FrameForge.Infrastructure;

namespace FrameForge.Cli.Tests;

public sealed class ServiceCommandsTests
{
    [Fact]
    public async Task MutationsRequireBothConsentAndConfirmationAndDryRunIsPure()
    {
        var runner = new FakeRunner();
        var confirmations = 0;
        var command = ServiceCommands.Create(new ContainerServiceLifecycle(runner), _ => { confirmations++; return false; });
        Assert.Equal(0, await command.Parse(["up", "mailpit", "--dry-run"]).InvokeAsync());
        Assert.Equal(2, await command.Parse(["up", "mailpit", "--yes"]).InvokeAsync());
        Assert.Equal(1, await command.Parse(["up", "mailpit", "--allow-network"]).InvokeAsync());
        Assert.Equal(1, confirmations);
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public async Task UnknownAndPostgresAreRejectedBeforeExecution()
    {
        var runner = new FakeRunner();
        var command = ServiceCommands.Create(new ContainerServiceLifecycle(runner));
        Assert.Equal(2, await command.Parse(["up", "postgresql", "--dry-run"]).InvokeAsync());
        Assert.Equal(2, await command.Parse(["down", "redis", "--yes"]).InvokeAsync());
        Assert.Equal(2, await command.Parse(["up", "minio", "--yes"]).InvokeAsync());
        Assert.Empty(runner.Commands);
    }

    private sealed class FakeRunner : ILocalDiagnosticCommandRunner
    {
        public List<string[]> Commands { get; } = [];
        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Commands.Add(arguments.ToArray());
            return Task.FromResult(new DiagnosticCommandResult(true, 0, "", "", ""));
        }
    }
}
