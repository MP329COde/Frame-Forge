using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class FrameworkRecipeBuilderTests
{
    [Theory]
    [InlineData(FrameworkRecipeBase.DotnetWebApi, "asp-net-core")]
    [InlineData(FrameworkRecipeBase.Avalonia, "avalonia")]
    [InlineData(FrameworkRecipeBase.React, "react")]
    public void PersonalRecipesExtendTheCatalogWithoutClaimingVerifiedSupport(FrameworkRecipeBase selection, string baseId)
    {
        var catalog = FrameworkCatalog.LoadEmbedded();
        var count = catalog.Frameworks.Count;
        var recipe = Build(selection, []) with { SupportLevel = FrameworkSupportLevel.Verified };

        catalog.AddPersonalRecipes([recipe]);

        var personal = catalog.FindById(recipe.Id)!;
        Assert.Equal(count + 1, catalog.Frameworks.Count);
        Assert.Equal("Personnel", personal.Category);
        Assert.Equal(recipe.Metadata!.Language, personal.Language);
        Assert.Equal(recipe.Metadata.Description, personal.Description);
        Assert.Equal(FrameworkSupportLevel.Experimental, personal.SupportLevel);
        Assert.Equal([baseId], personal.AssociatedFrameworkIds);
        Assert.Equal([recipe.Id], personal.RecipeIds);
        Assert.Contains(personal, catalog.Search("multiligne"));
    }

    [Fact]
    public void PersonalCatalogAdditionIsAtomicAndNeverOverridesAnExistingFramework()
    {
        var catalog = FrameworkCatalog.LoadEmbedded();
        var original = catalog.FindById("asp-net-core");
        var count = catalog.Frameworks.Count;
        var personal = Build(FrameworkRecipeBase.DotnetWebApi, []);

        Assert.Throws<InvalidDataException>(() => catalog.AddPersonalRecipes(
            [personal, personal with { Id = "asp-net-core", FrameworkId = "asp-net-core" }]));

        Assert.Same(original, catalog.FindById("asp-net-core"));
        Assert.Null(catalog.FindById(personal.Id));
        Assert.Equal(count, catalog.Frameworks.Count);
    }
    [Theory]
    [InlineData(FrameworkRecipeBase.DotnetWebApi, "webapi")]
    [InlineData(FrameworkRecipeBase.Avalonia, "avalonia.app")]
    [InlineData(FrameworkRecipeBase.React, "react-ts")]
    public void BuildRoundTripsAllTextFilesAndMetadata(FrameworkRecipeBase selection, string expectedTemplate)
    {
        var recipe = Build(selection,
            [new("docs/échantillon.md", "Bonjour {{_label}}\n"), new("empty.txt", "")],
            [new("_label", "Texte utilisateur", true, false), new("unused", "Définition conservée", false, false)]);
        using var stream = new MemoryStream(RecipeLoader.Serialize(recipe));
        var reloaded = RecipeLoader.Load(stream);
        Assert.Equal(recipe.Metadata, reloaded.Metadata);
        Assert.Equal(recipe.Variables, reloaded.Variables);
        Assert.Equal(recipe.Steps, reloaded.Steps);
        Assert.Equal(expectedTemplate, reloaded.Generator switch
        {
            DotnetTemplateGenerator dotnet => dotnet.TemplateName,
            CreateViteGenerator vite => vite.TemplateName,
            _ => throw new InvalidOperationException()
        });

        var missing = ProjectGenerationPlanner.CreatePlan(reloaded, "Demo", ".");
        Assert.Contains(missing.BlockingIssues, issue => issue.Code == "variable-required");
        var plan = ProjectGenerationPlanner.CreatePlan(reloaded, "Demo", ".",
            variableValues: new Dictionary<string, string> { ["_label"] = "$1 \"\\\n{{literal}}" });
        Assert.False(plan.HasUnimplementedRecipeSteps);
        Assert.DoesNotContain(plan.BlockingIssues, issue => issue.Code.Contains("variable", StringComparison.Ordinal));
        Assert.Contains(plan.Files, file => file.Path == Path.Combine("docs", "échantillon.md")
            && file.Content == "Bonjour $1 \"\\\n{{literal}}\n" && file.Action == PlannedFileAction.Create);
        Assert.Contains(plan.Files, file => file.Path == "empty.txt" && file.Content == "");
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("data/../outside.txt")]
    [InlineData("/outside.txt")]
    [InlineData("C:/outside.txt")]
    [InlineData(@"data\outside.txt")]
    [InlineData("data//outside.txt")]
    [InlineData("data/CON.txt")]
    [InlineData("data/file. ")]
    [InlineData(".git/config")]
    public void BuildRejectsUnsafePaths(string path) =>
        Assert.Throws<InvalidDataException>(() => Build(FrameworkRecipeBase.DotnetWebApi, [new(path, "text")]));

    [Theory]
    [InlineData("Program.cs", "program.CS")]
    [InlineData("custom.txt", "CUSTOM.TXT")]
    [InlineData("custom", "custom/child.txt")]
    [InlineData("custom/child.txt", "CUSTOM")]
    [InlineData("frameforge.json", "other.txt")]
    public void PlanRejectsDuplicateGeneratorManifestAndFileDirectoryCollisions(string first, string second) =>
        Assert.Throws<InvalidOperationException>(() => Build(FrameworkRecipeBase.DotnetWebApi,
            [new(first, "one"), new(second, "two")]));

    [Fact]
    public void ActualProjectNameIsUsedForCollisionDetection()
    {
        var recipe = Build(FrameworkRecipeBase.DotnetWebApi, [new("Demo.csproj", "text")]);
        Assert.Throws<InvalidOperationException>(() => ProjectGenerationPlanner.CreatePlan(recipe, "Demo", "."));
    }

    [Theory]
    [InlineData("docs/README.md", null)]
    [InlineData("dockerfile", "docker")]
    public void InlineFilesCannotOverwriteTemplateOrModuleFiles(string path, string? moduleId)
    {
        var source = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
        var recipe = source with { Steps = [.. source.Steps, new CreateFileRecipeStep(path, "text")] };
        Assert.Throws<InvalidOperationException>(() => ProjectGenerationPlanner.CreatePlan(recipe, "Demo", ".",
            requestedModuleIds: moduleId is null ? [] : [moduleId]));
    }

    [Fact]
    public void MultipleNpmPackagesShareTheDeclaredLockfile()
    {
        var source = RecipeCatalog.LoadEmbedded().FindById("react")!;
        var recipe = source with
        {
            Steps =
            [
                new AddPackageReferenceRecipeStep(RecipePackageManager.Npm, "first", "1.0.0"),
                new AddPackageReferenceRecipeStep(RecipePackageManager.Npm, "second", "1.0.0")
            ]
        };
        var plan = ProjectGenerationPlanner.CreatePlan(recipe, "Demo", ".");
        Assert.Single(plan.Files, file => file.Path == "package-lock.json");
    }

    [Theory]
    [InlineData("""{"kind":"create-file","filePath":"file.txt"}""")]
    [InlineData("""{"kind":"create-file","filePath":"../file.txt","content":""}""")]
    [InlineData("""{"kind":"create-file","filePath":"file.txt","content":"","script":"echo no"}""")]
    [InlineData("""{"kind":"create-file","filePath":"file.txt","content":"{{missing}}"}""")]
    [InlineData("""{"kind":"create-file","filePath":"file.txt","content":"{{_label"}""")]
    [InlineData("""{"kind":"create-file","filePath":"file.txt","content":null}""")]
    [InlineData("""{"kind":"create-file","filePath":"file.txt","content":"","content":"duplicate"}""")]
    public void StrictLoaderRejectsMalformedInlineFiles(string step)
    {
        var json = Encoding.UTF8.GetString(RecipeLoader.Serialize(Build(FrameworkRecipeBase.DotnetWebApi, [])))
            .Replace("\"steps\":[]", $"\"steps\":[{step}]", StringComparison.Ordinal);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Assert.Throws<JsonException>(() => RecipeLoader.Load(stream));
    }

    [Fact]
    public void MissingBaseAndOversizedContentAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => FrameworkRecipeBuilder.Build("Custom", "Description", "C#", null, [], []));
        Assert.Throws<JsonException>(() => Build(FrameworkRecipeBase.DotnetWebApi, [new("file.txt", new string('x', 64_001))]));
        Assert.Throws<JsonException>(() => Build(FrameworkRecipeBase.DotnetWebApi, [new("file.txt", "\0")]));
    }

    private static RecipeDefinition Build(
        FrameworkRecipeBase selection,
        IReadOnlyList<FrameworkDraftFile> files,
        IReadOnlyList<RecipeVariable>? variables = null) =>
        FrameworkRecipeBuilder.Build("Mon framework", "Description\nmultiligne", "Métadonnée libre", selection,
            files, variables ?? []);
}
