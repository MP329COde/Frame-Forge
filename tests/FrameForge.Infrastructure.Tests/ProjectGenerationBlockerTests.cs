using FrameForge.Core;
using FrameForge.Infrastructure;
using Xunit;

namespace FrameForge.Infrastructure.Tests;

public sealed class ProjectGenerationBlockerTests
{
    [Fact]
    public async Task GeneratorDoesNotStartWhenARequiredToolIsMissing()
    {
        var outputDirectory = Path.Combine(
            Path.GetTempPath(),
            $"frameforge-blocked-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);

        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "DemoApi", outputDirectory);
            var toolChecks = plan.Tools.ToDictionary(
                tool => tool.Tool,
                _ => new RecipeToolCheckResult(["1.0.0"]));
            toolChecks[RecipeTool.Dotnet] = new RecipeToolCheckResult(
                Array.Empty<string>(),
                "SDK .NET 10 introuvable.",
                IsMissing: true);
            var blockedPlan = plan.WithToolChecks(toolChecks);
            var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                generator.GenerateAsync(blockedPlan));

            Assert.Contains("SDK .NET 10 introuvable", exception.Message, StringComparison.Ordinal);
            Assert.Empty(Directory.GetDirectories(outputDirectory));
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }
}
