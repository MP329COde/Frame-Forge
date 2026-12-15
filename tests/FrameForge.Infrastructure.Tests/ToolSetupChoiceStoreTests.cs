using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class ToolSetupChoiceStoreTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("frameforge-choices-test-").FullName;

    public void Dispose() => Directory.Delete(directory, true);

    [Fact]
    public void SkippedToolsArePersistedAndClearable()
    {
        var path = Path.Combine(directory, "choices.json");
        var store = new ToolSetupChoiceStore(path);
        store.Skip("node");
        store.MarkWizardCompleted();

        var reloaded = new ToolSetupChoiceStore(path).Load();
        Assert.True(reloaded.WizardCompleted);
        Assert.Contains("node", reloaded.SkippedToolIds);
        Assert.DoesNotContain("node", store.Unskip("node").SkippedToolIds);

        store.Skip("yarn");
        var cleared = store.Reset();
        Assert.False(cleared.WizardCompleted);
        Assert.Empty(new ToolSetupChoiceStore(path).Load().SkippedToolIds);
    }

    [Fact]
    public void CorruptFileIsIgnoredWithoutCrash()
    {
        var path = Path.Combine(directory, "choices.json");
        File.WriteAllText(path, "{ pas du json");
        Assert.Empty(new ToolSetupChoiceStore(path).Load().SkippedToolIds);
    }

    [Fact]
    public void LimitationsAreComputedFromRealRecipesAndRefusalKeepsOtherRecipes()
    {
        var tools = ToolchainCatalog.LoadEmbedded();
        var recipes = RecipeCatalog.LoadEmbedded();

        var node = ToolLimitationAdvisor.For(tools, recipes, "node");
        Assert.Contains(recipes.Recipes.Single(r => r.Id == "react").Name, node.BlockedRecipes);
        Assert.DoesNotContain(recipes.Recipes.Single(r => r.Id == "asp-net-core").Name, node.BlockedRecipes);
        Assert.Contains(recipes.Recipes.Single(r => r.Id == "asp-net-core").Name, node.RemainingRecipes);
        Assert.Contains("restent disponibles", node.Message, StringComparison.Ordinal);

        var dotnet = ToolLimitationAdvisor.For(tools, recipes, "dotnet-sdk");
        Assert.All(dotnet.BlockedRecipes, name => Assert.Contains(recipes.Recipes, r => r.Name == name && ToolLimitationAdvisor.RequiredToolIds(r).Contains("dotnet-sdk")));
        Assert.Contains("Sans SDK .NET 10", dotnet.Message, StringComparison.Ordinal);

        var yarn = ToolLimitationAdvisor.For(tools, recipes, "yarn");
        Assert.Empty(yarn.BlockedRecipes);
    }
}
