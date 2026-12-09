using FrameForge.Core;
using FrameForge.Infrastructure;
using Xunit;

namespace FrameForge.Infrastructure.Tests;

public sealed class RecipeToolAvailabilityProbeTests
{
    [Fact]
    public async Task DetectsInstalledDotnetSdkVersionsForGenerationPlan()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DemoApi",
            Path.Combine(Path.GetTempPath(), "frameforge-tool-probe"));

        var results = await RecipeToolAvailabilityProbe.CheckAsync(plan.Tools);
        var dotnet = Assert.IsType<RecipeToolCheckResult>(results[RecipeTool.Dotnet]);

        Assert.Null(dotnet.Error);
        Assert.NotEmpty(dotnet.DetectedVersions);
        Assert.Equal(
            PlannedToolStatus.Available,
            plan.WithToolChecks(results).Tools.Single(tool => tool.Tool == RecipeTool.Dotnet).Status);
    }

    [Fact]
    public async Task HonorsCancellationBeforeStartingToolChecks()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DemoApi",
            Path.Combine(Path.GetTempPath(), "frameforge-tool-probe-cancelled"));
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            RecipeToolAvailabilityProbe.CheckAsync(plan.Tools, cancellationSource.Token));
    }
}
