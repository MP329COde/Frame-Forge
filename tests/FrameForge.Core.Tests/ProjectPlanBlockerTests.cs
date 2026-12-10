using FrameForge.Core;
using Xunit;

namespace FrameForge.Core.Tests;

public sealed class ProjectPlanBlockerTests
{
    [Fact]
    public void UncheckedRequiredToolsPreventPlanExecutionWithClearCauses()
    {
        var plan = CreatePlan();

        Assert.False(plan.IsExecutable);
        Assert.Contains(plan.BlockingIssues, blocker =>
            blocker.Message.Contains("n'a pas été vérifiée", StringComparison.Ordinal));
    }

    [Fact]
    public void UnknownModulesPreventPlanExecutionAndNameTheCause()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DemoApi",
            Path.Combine(Path.GetTempPath(), "frameforge-plan-unknown-module"),
            ["module-inconnu"]);

        Assert.False(plan.IsExecutable);
        Assert.Contains(plan.BlockingIssues, blocker =>
            blocker.Message.Contains("module-inconnu", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingAndIncompatibleToolsAreBlockingIssues()
    {
        var plan = CreatePlan();
        var checks = plan.Tools.ToDictionary(
            tool => tool.Tool,
            _ => new RecipeToolCheckResult(["1.0.0"]));
        checks[RecipeTool.Dotnet] = new RecipeToolCheckResult([], "SDK .NET 10 introuvable.", IsMissing: true);

        var blockedPlan = plan.WithToolChecks(checks);

        Assert.False(blockedPlan.IsExecutable);
        Assert.Contains(blockedPlan.BlockingIssues, blocker =>
            blocker.Message.Contains("SDK .NET 10 introuvable", StringComparison.Ordinal));
        Assert.Contains(blockedPlan.MissingTools, tool => tool.Tool == RecipeTool.Dotnet);

        var dotnet = Assert.Single(plan.Tools, tool => tool.Tool == RecipeTool.Dotnet);
        Assert.NotEmpty(dotnet.RequiredVersionRanges);
        checks[RecipeTool.Dotnet] = new RecipeToolCheckResult(["0.0.1"]);

        var incompatiblePlan = plan.WithToolChecks(checks);

        Assert.False(incompatiblePlan.IsExecutable);
        Assert.Contains(incompatiblePlan.BlockingIssues, blocker =>
            blocker.Message.Contains("incompatible", StringComparison.OrdinalIgnoreCase));
    }

    private static ProjectGenerationPlan CreatePlan() =>
        ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DemoApi",
            Path.Combine(Path.GetTempPath(), "frameforge-plan-blockers"));
}
