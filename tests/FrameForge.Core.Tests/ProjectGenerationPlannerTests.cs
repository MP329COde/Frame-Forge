using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ProjectGenerationPlannerTests
{
    [Fact]
    public void CreatePlan_UsesFixedExecutableAndSeparatedArguments()
    {
        var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "Demo", "/tmp/frameforge-output");

        Assert.Equal("dotnet", plan.Executable);
        Assert.Equal("Demo", plan.ProjectName);
        Assert.Equal(Path.Combine("/tmp/frameforge-output", "Demo"), plan.TargetPath);
        Assert.Equal(
            [
                "new",
                "webapi",
                "--name",
                "Demo",
                "--output",
                plan.StagingPath,
                "--framework",
                "net10.0",
                "--no-restore"
            ],
            plan.Arguments);
    }

    [Theory]
    [InlineData("../outside", "/tmp")]
    [InlineData("CON", "/tmp")]
    [InlineData("Demo", "")]
    public void CreatePlan_RejectsInvalidInputs(string name, string outputDirectory)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            ProjectGenerationPlanner.CreatePlan("asp-net-core", name, outputDirectory));
    }

    [Fact]
    public void CreatePlan_RejectsTemplatesWithoutExecutableRecipes()
    {
        Assert.Throws<NotSupportedException>(() =>
            ProjectGenerationPlanner.CreatePlan("unknown", "Demo", "/tmp"));
    }

    [Fact]
    public void CreatePlan_MarksAvaloniaAsLocalAndReactAsNetworkDependent()
    {
        var avaloniaPlan = ProjectGenerationPlanner.CreatePlan("avalonia", "DesktopDemo", "/tmp");
        var reactPlan = ProjectGenerationPlanner.CreatePlan("react", "WebDemo", "/tmp");

        Assert.Equal("dotnet", avaloniaPlan.Executable);
        Assert.False(avaloniaPlan.RequiresNetwork);
        Assert.Equal("npm", reactPlan.Executable);
        Assert.True(reactPlan.RequiresNetwork);
        Assert.Contains("--package=create-vite@9.4.0", reactPlan.Arguments);
    }

    [Fact]
    public void CreatePlan_UsesTheEmbeddedRecipeCatalog()
    {
        var catalog = RecipeCatalog.LoadEmbedded();
        var recipe = catalog.FindById("asp-net-core");
        var generator = Assert.IsType<DotnetTemplateGenerator>(recipe?.Generator);

        var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "Demo", "/tmp");

        Assert.Equal(generator.TemplateName, plan.Arguments[1]);
        Assert.Equal(
            generator.ExpectedFiles.Select(file => file.Replace("{projectName}", "Demo", StringComparison.Ordinal)),
            plan.ExpectedFiles);
    }
}
