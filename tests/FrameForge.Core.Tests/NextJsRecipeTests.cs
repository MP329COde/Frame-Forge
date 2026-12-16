using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class NextJsRecipeTests
{
    [Fact]
    public void NextJsRecipePlansOfflineFilesWithMatchingCatalogEntry()
    {
        var framework = FrameworkCatalog.LoadEmbedded().FindById("nextjs")!;
        Assert.Contains("nextjs", framework.RecipeIds);
        var plan = ProjectGenerationPlanner.CreatePlan("nextjs", "Demo", ".");

        Assert.Equal("nextjs", plan.Recipe.FrameworkId);
        Assert.IsType<DeclarativeFilesGenerator>(plan.Recipe.Generator);
        Assert.True(plan.IsExecutable);
        Assert.False(plan.RequiresNetwork);
        Assert.Empty(plan.Commands);
        Assert.Empty(plan.Tools);
        Assert.Contains(plan.Files, file => file.Path == Path.Combine("app", "layout.tsx"));
        Assert.Contains(plan.Files, file => file.Path == Path.Combine("app", "page.tsx"));
        Assert.Contains(plan.Files, file => file.Path == Path.Combine("launcher", "next.mjs")
            && file.Content!.Contains("NEXT_TELEMETRY_DISABLED", StringComparison.Ordinal));
        var package = plan.Files.Single(file => file.Path == "package.json");
        using var json = JsonDocument.Parse(package.Content!);
        Assert.Equal("16.5.1", json.RootElement.GetProperty("dependencies").GetProperty("next").GetString());
        Assert.Equal("node launcher/next.mjs build", json.RootElement.GetProperty("scripts").GetProperty("build").GetString());
    }
}
