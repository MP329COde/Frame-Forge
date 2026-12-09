using FrameForge.Core;
using Xunit;

namespace FrameForge.Core.Tests;

public sealed class ProjectGenerationPlanInventoryTests
{
    [Theory]
    [InlineData("asp-net-core", "DemoApi")]
    [InlineData("avalonia", "DemoDesktop")]
    [InlineData("react", "DemoWeb")]
    public void PlanInventoriesCommandsFilesToolsAndRisks(string templateId, string projectName)
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            templateId,
            projectName,
            Path.Combine(Path.GetTempPath(), "frameforge-plan-inventory"));

        Assert.NotEmpty(plan.Commands);
        Assert.Equal(plan.Executable, plan.Commands[0].Executable);
        Assert.Equal(plan.Arguments, plan.Commands[0].Arguments);
        Assert.NotEmpty(plan.Files);
        Assert.All(plan.ExpectedFiles, expected =>
            Assert.Contains(plan.Files, file => file.Path == expected));
        Assert.NotEmpty(plan.Tools);
        Assert.All(plan.Tools, tool => Assert.Equal(PlannedToolStatus.NotChecked, tool.Status));
        var plannedProjectName = Assert.Single(
            plan.Variables,
            variable => variable.Definition.Id == "projectName");
        Assert.True(plannedProjectName.IsProvided);
        Assert.Equal(projectName, plannedProjectName.Value);
        Assert.NotNull(plan.Packages);
        Assert.NotNull(plan.Variables);
        Assert.NotNull(plan.NetworkAccesses);
        Assert.NotNull(plan.Risks);
    }

    [Fact]
    public void ToolChecksDistinguishMissingToolsFromFailedChecks()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DemoApi",
            Path.Combine(Path.GetTempPath(), "frameforge-plan-tool-checks"));
        var tool = Assert.IsType<PlannedTool>(plan.Tools.First());

        var missingPlan = plan.WithToolChecks(new Dictionary<RecipeTool, RecipeToolCheckResult>
        {
            [tool.Tool] = new(Array.Empty<string>(), "Outil absent.", IsMissing: true)
        });

        Assert.Equal(PlannedToolStatus.Missing, Assert.Single(missingPlan.MissingTools).Status);
        Assert.Equal("Outil absent.", missingPlan.MissingTools[0].Details);

        var failedPlan = plan.WithToolChecks(new Dictionary<RecipeTool, RecipeToolCheckResult>
        {
            [tool.Tool] = new(Array.Empty<string>(), "Le processus a expiré.")
        });

        Assert.Equal(PlannedToolStatus.CheckFailed, Assert.Single(failedPlan.MissingTools).Status);
        Assert.Contains(failedPlan.Risks, risk => risk.Message.Contains("a expiré", StringComparison.Ordinal));
    }

    [Fact]
    public void PlanIncludesFrameForgeManifestAndGeneratedPackageModification()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "react",
            "DemoWeb",
            Path.Combine(Path.GetTempPath(), "frameforge-react-inventory"));

        Assert.Contains(plan.Files, file =>
            file.Path == "frameforge.json" && file.Action == PlannedFileAction.Create);
        Assert.Contains(plan.Files, file =>
            file.Path == "package.json" && file.Action == PlannedFileAction.CreateAndModify);
    }

    [Fact]
    public void PlanIncludesRenderedDeclaredTemplateFiles()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DemoApi",
            Path.Combine(Path.GetTempPath(), "frameforge-template-inventory"));
        var templateFile = Assert.Single(
            plan.Files,
            file => file.Path == Path.Combine("docs", "README.md"));

        Assert.Equal(PlannedFileAction.Create, templateFile.Action);
        Assert.Equal("# DemoApi\n\nProjet généré avec FrameForge.\n", templateFile.Content);
        Assert.False(plan.HasUnimplementedRecipeSteps);
        Assert.Equal("1.0.0", plan.RecipeVersion);
        Assert.Contains(plan.Files, file =>
            file.Path == "appsettings.json" && file.Action == PlannedFileAction.CreateAndModify);
        Assert.Contains(plan.Files, file =>
            file.Path == Path.Combine("config", "frameforge.xml")
            && file.Action == PlannedFileAction.CreateAndModify);
        Assert.Contains(plan.Files, file =>
            file.Path == Path.Combine("config", "frameforge.yaml")
            && file.Action == PlannedFileAction.CreateAndModify);
        Assert.Contains(plan.Files, file =>
            file.Path == Path.Combine("config", "frameforge.toml")
            && file.Action == PlannedFileAction.CreateAndModify);
        Assert.Contains(plan.Commands, command =>
            command.Executable == "git" && command.Arguments.SequenceEqual(["init"]));
        Assert.Equal("DemoApi", RecipeVariableSubstitutor.Substitute("{{projectName}}", plan.Variables));
        Assert.Throws<InvalidOperationException>(() =>
            RecipeVariableSubstitutor.Substitute("{{missingVariable}}", plan.Variables));
        Assert.Throws<InvalidOperationException>(() =>
            RecipeVariableSubstitutor.Substitute("{{projectName", plan.Variables));
    }
}
