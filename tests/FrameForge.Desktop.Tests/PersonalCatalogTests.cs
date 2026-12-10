using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class PersonalCatalogTests : IDisposable
{
    private readonly string directory = Path.Combine(Directory.GetCurrentDirectory(), $"personal-catalog-{Guid.NewGuid():N}");

    public PersonalCatalogTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task LegacyRecipeOffersGitOnlyAsExplicitChoice()
    {
        var store = new LocalFrameworkRecipeStore(Path.Combine(directory, "recipes"));
        var draft = FrameworkRecipeBuilder.Build("Ancien projet", "Recette v1", "C#",
            FrameworkRecipeBase.DotnetWebApi, [new("hello.txt", "Bonjour")], []);
        var legacy = draft with
        {
            RequiredTools = [.. draft.RequiredTools, new RecipeToolRequirement(RecipeTool.Git, [])],
            Steps = [.. draft.Steps, new InitializeGitRecipeStep()]
        };
        store.Save(legacy);
        var shell = CreateShell(store, new CapturingGeneration());
        shell.UseFrameworkForProjectCommand.Execute(legacy.Id);
        var wizard = shell.NewProjectScreen;
        wizard.NewProjectName = "AncienProjet";
        wizard.OutputDirectory = directory;
        Assert.True(wizard.CanInitializeGit);
        Assert.False(wizard.InitializeGit);

        await wizard.PreviewProjectPlanCommand.ExecuteAsync(null);
        Assert.True(wizard.HasPlanPreview, wizard.GenerationMessage);
        Assert.Contains("Ancienne étape Git", wizard.PlanPreviewText, StringComparison.Ordinal);
        Assert.DoesNotContain("--init-git", wizard.EquivalentCliCommand, StringComparison.Ordinal);
        wizard.InitializeGit = true;
        Assert.False(wizard.HasPlanPreview);
        await wizard.PreviewProjectPlanCommand.ExecuteAsync(null);
        Assert.True(wizard.HasPlanPreview, wizard.GenerationMessage);
        Assert.Contains("--init-git", wizard.EquivalentCliCommand, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavedRecipeAppearsImmediatelyAndCanGenerateWithVariablesAfterRestart()
    {
        var store = new LocalFrameworkRecipeStore(Path.Combine(directory, "recipes"));
        var shell = CreateShell(store, new CapturingGeneration());
        var draft = shell.FrameworkDraftScreen;
        draft.Name = "Mon framework personnel";
        draft.Description = "Une recette personnelle réelle.";
        draft.Language = "C#";
        draft.SelectedBaseGenerator = FrameworkRecipeBase.DotnetWebApi;
        draft.FilePathInput = "hello.txt";
        draft.AddFileCommand.Execute(null);
        draft.VariableNameInput = "greeting";
        draft.AddVariableCommand.Execute(null);
        draft.Content = "{{greeting}} {{projectName}}";
        draft.SaveRecipeCommand.Execute(null);

        Assert.Contains("enregistrée", draft.RecipeStatus);
        Assert.Contains("Personnel", shell.CatalogScreen.CategoryOptions);
        shell.CatalogScreen.SelectedCategory = "Personnel";
        var card = Assert.Single(shell.CatalogScreen.FilteredFrameworks);
        Assert.Contains(shell.AvailableTemplates, template => template.Framework.Id == card.Framework.Id);
        shell.OpenFrameworkDetailsCommand.Execute(card);
        Assert.Contains(shell.FrameworkDetailScreen.SelectedFrameworkStructure, file => file.Path == "hello.txt");

        var generator = new CapturingGeneration();
        var restarted = CreateShell(store, generator);
        restarted.UseFrameworkForProjectCommand.Execute(card.Framework.Id);
        var wizard = restarted.NewProjectScreen;
        var variable = Assert.Single(wizard.RecipeVariables);
        Assert.Empty(variable.Value);
        variable.Value = "Bonjour";
        wizard.NewProjectName = "Demo";
        wizard.OutputDirectory = directory;
        await wizard.PreviewProjectPlanCommand.ExecuteAsync(null);
        Assert.True(wizard.HasPlanPreview, wizard.GenerationMessage);
        Assert.False(wizard.HasEquivalentCliCommand);
        wizard.IsPlanReviewed = true;
        Assert.True(wizard.CanGenerateProject, wizard.PlanPreviewText);
        await wizard.GenerateProjectCommand.ExecuteAsync(null);

        Assert.NotNull(generator.Plan);
        Assert.Contains(generator.Plan.Files, file => file.Path == "hello.txt" && file.Content == "Bonjour Demo");
        variable.Value = "Modifié";
        Assert.False(wizard.HasPlanPreview);
        Assert.DoesNotContain("Bonjour", File.ReadAllText(Path.Combine(directory, "recipes", $"{card.Framework.Id}.json")));
    }

    [Fact]
    public void CorruptPersonalRecipePreservesTheEmbeddedCatalogAndReportsTheFailure()
    {
        var recipesDirectory = Path.Combine(directory, "recipes");
        Directory.CreateDirectory(recipesDirectory);
        File.WriteAllText(Path.Combine(recipesDirectory, "invalid.json"), "{}");

        var shell = CreateShell(new LocalFrameworkRecipeStore(recipesDirectory), new CapturingGeneration());

        Assert.NotNull(shell.PersonalRecipeError);
        Assert.Equal(FrameworkCatalog.LoadEmbedded().Frameworks.Count, shell.CatalogScreen.FilteredFrameworks.Count);
        Assert.Equal(
            RecipeCatalog.LoadEmbedded().Recipes.Select(recipe => recipe.FrameworkId).Order(StringComparer.Ordinal),
            shell.AvailableTemplates.Select(template => template.Framework.Id).Order(StringComparer.Ordinal));
    }

    private static MainWindowViewModel CreateShell(LocalFrameworkRecipeStore store, CapturingGeneration generator) =>
        new(FrameworkCatalog.LoadEmbedded(), null, generator, frameworkRecipeStore: store);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private sealed class CapturingGeneration : IProjectGenerationService
    {
        public ProjectGenerationPlan? Plan { get; private set; }

        public Task<ProjectGenerationResult> GenerateAsync(ProjectGenerationPlan plan, bool allowNetwork,
            CancellationToken cancellationToken, IProgress<ProjectGenerationOutput>? progress = null)
        {
            Plan = plan;
            return Task.FromResult(new ProjectGenerationResult(plan.TargetPath, "", ""));
        }
    }
}
