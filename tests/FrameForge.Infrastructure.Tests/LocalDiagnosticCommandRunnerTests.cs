using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalDiagnosticCommandRunnerTests
{
    [Fact]
    public async Task RunAsync_EnforcesTheConfiguredTimeout()
    {
        var runner = new LocalDiagnosticCommandRunner(
            TimeSpan.FromMilliseconds(10),
            static (_, cancellationToken) =>
                Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));

        var result = await runner.RunAsync("dotnet", ["--list-sdks"]);

        Assert.False(result.Started);
        Assert.Contains("dépassé", result.FailureDetails);
    }

    [Fact]
    public async Task RunAsync_HonorsCancellationBeforeStartingAProcess()
    {
        var runner = new LocalDiagnosticCommandRunner();
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunAsync("dotnet", ["--list-sdks"], cancellationSource.Token));
    }
}
