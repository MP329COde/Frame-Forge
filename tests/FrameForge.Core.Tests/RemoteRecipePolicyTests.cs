using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class RemoteRecipePolicyTests
{
    private const string Valid = """
        {"schemaVersion":1,"id":"remote-demo","version":"1.0.0","frameworkId":"remote-demo",
        "name":"Démonstration","supportLevel":"experimental","requiredTools":[],
        "variables":[{"id":"projectName","description":"Nom","required":true,"secret":false}],
        "modules":[],"generator":{"kind":"declarative-files"},"templates":[],
        "steps":[{"kind":"create-file","filePath":"README.md","content":"Projet {{projectName}}\n$(not-executed)"}]}
        """;

    [Fact]
    public void InlineOnlyPolicyUsesRealPlannerAndDoesNotInventScaffoldFiles()
    {
        var recipe = RemoteRecipePolicy.LoadInline(Valid);
        var plan = RemoteRecipePolicy.CreatePlan(recipe, "Demo", ".");
        Assert.Empty(plan.Commands);
        Assert.Empty(plan.Tools);
        Assert.False(plan.RequiresNetwork);
        var files = RemoteRecipePolicy.CompleteFiles(plan);
        Assert.Equal(2, files.Count);
        Assert.Equal("Projet Demo\n$(not-executed)", files.Single(file => file.Path == "README.md").Content);
        using var manifest = JsonDocument.Parse(files.Single(file => file.Path == "frameforge.json").Content!);
        Assert.Equal("remote-demo", manifest.RootElement.GetProperty("templateId").GetString());
    }

    [Theory]
    [InlineData("\"kind\":\"declarative-files\"", "\"kind\":\"declarative-files\",\"url\":\"https://evil.invalid/a\"")]
    [InlineData("\"kind\":\"declarative-files\"", "\"kind\":\"shell\",\"command\":\"touch marker\"")]
    [InlineData("\"modules\":[]", "\"modules\":[\"docker\"]")]
    [InlineData("\"templates\":[]", "\"templates\":[{\"id\":\"evil\",\"files\":[{\"sourcePath\":\"https://evil.invalid/a\",\"destinationPath\":\"a\"}]}]")]
    [InlineData("\"filePath\":\"README.md\"", "\"filePath\":\"../escape\"")]
    [InlineData("\"filePath\":\"README.md\"", "\"filePath\":\"CON.txt\"")]
    [InlineData("\"filePath\":\"README.md\"", "\"filePath\":\".git/config\"")]
    [InlineData("\"filePath\":\"README.md\"", "\"filePath\":\"frameforge.json\"")]
    [InlineData("\"content\":\"Projet", "\"content\":\"{{unknown}} Projet")]
    [InlineData("\"required\":true,\"secret\":false", "\"required\":true,\"secret\":true")]
    [InlineData("\"id\":\"remote-demo\"", "\"id\":\"asp-net-core\"")]
    [InlineData("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1")]
    [InlineData("\"schemaVersion\":1", "\"schemaVersion\":1,\"url\":\"https://evil.invalid\"")]
    [InlineData("\"schemaVersion\":1", "\"schemaVersion\":1,\"options\":{\"allowInitializeGit\":true,\"architectures\":[],\"licenses\":[]}")]
    [InlineData("\"kind\":\"create-file\"", "\"kind\":\"run-executable\"")]
    public void HostileOrUnplannableFormsAreRejected(string original, string replacement)
    {
        var json = Valid.Replace(original, replacement, StringComparison.Ordinal);
        Assert.ThrowsAny<Exception>(() =>
        {
            var recipe = RemoteRecipePolicy.LoadInline(json);
            _ = RemoteRecipePolicy.CreatePlan(recipe, "Demo", ".");
        });
    }

    [Fact]
    public void NativeGeneratorsAndCommandStepsAreNotSilentlyTurnedIntoInlineRecipes()
    {
        foreach (var recipe in RecipeCatalog.LoadEmbedded().Recipes)
        {
            if (recipe.Generator is DeclarativeFilesGenerator && recipe.RequiredTools.Count == 0
                && recipe.Steps.All(step => step is CreateFileRecipeStep)) continue;
            Assert.ThrowsAny<Exception>(() =>
                RemoteRecipePolicy.LoadInline(Encoding.UTF8.GetString(RecipeLoader.Serialize(recipe))));
        }
    }

    [Theory]
    [InlineData("git-option")]
    [InlineData("legacy-git")]
    [InlineData("unused-template")]
    [InlineData("unused-secret")]
    public void DirectPlanningCannotBypassRemotePolicyThroughGenericPlannerNormalization(string form)
    {
        var recipe = RemoteRecipePolicy.LoadInline(Valid);
        recipe = form switch
        {
            "git-option" => recipe with { Options = new RecipeOptions(true, [], []) },
            "legacy-git" => recipe with
            {
                RequiredTools = [new RecipeToolRequirement(RecipeTool.Git, [])],
                Steps = [.. recipe.Steps, new InitializeGitRecipeStep()]
            },
            "unused-template" => recipe with
            {
                Templates = [new RecipeTemplate("unused", [new RecipeTemplateFile("README.md", "README.md")])]
            },
            _ => recipe with { Variables = [.. recipe.Variables, new RecipeVariable("unused", "Secret", false, true)] }
        };

        Assert.Throws<InvalidDataException>(() => RemoteRecipePolicy.CreatePlan(recipe, "Demo", "."));
    }
}
