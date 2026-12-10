using FrameForge.Core;
using FrameForge.Infrastructure;
using System.Text.Json.Nodes;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalFrameworkRecipeStoreTests
{
    [Fact]
    public async Task LegacySavedRecipeRequiresExplicitGitAndRemainsUnchanged()
    {
        var root = CreateDirectory();
        try
        {
            var draft = FrameworkRecipeBuilder.Build("Ancienne recette", "Recette v1", "C#",
                FrameworkRecipeBase.DotnetWebApi, [new("hello.txt", "Bonjour {{projectName}}")], []);
            var legacy = draft with
            {
                Generator = new DeclarativeFilesGenerator(),
                RequiredTools = [new RecipeToolRequirement(RecipeTool.Git, [])],
                Steps = [.. draft.Steps, new InitializeGitRecipeStep()]
            };
            var recipesDirectory = Path.Combine(root, "recipes");
            Directory.CreateDirectory(recipesDirectory);
            var savedPath = Path.Combine(recipesDirectory, $"{legacy.Id}.json");
            var document = JsonNode.Parse(RecipeLoader.Serialize(legacy))!.AsObject();
            Assert.True(document.Remove("options"));
            var savedJson = document.ToJsonString();
            await File.WriteAllTextAsync(savedPath, savedJson);
            var stored = new LocalFrameworkRecipeStore(recipesDirectory).FindById(legacy.Id)!;
            Assert.Null(stored.Options);
            Assert.Contains(stored.Steps, step => step is InitializeGitRecipeStep);
            Assert.True(ProjectGenerationPlanner.AllowsOptionalGit(stored));

            var defaultPlan = ProjectGenerationPlanner.CreatePlan(stored, "LegacyDefault", root);
            Assert.Contains(defaultPlan.Risks, risk => risk.Message.Contains("Ancienne étape Git", StringComparison.Ordinal));
            Assert.DoesNotContain(defaultPlan.Commands, command => command.Executable == "git");
            Assert.DoesNotContain(defaultPlan.Tools, tool => tool.Tool == RecipeTool.Git);
            var defaultResult = await CreateGenerator().GenerateAsync(defaultPlan);
            Assert.False(Directory.Exists(Path.Combine(defaultResult.ProjectPath, ".git")));
            Assert.Equal("Bonjour LegacyDefault", await File.ReadAllTextAsync(Path.Combine(defaultResult.ProjectPath, "hello.txt")));
            var defaultManifest = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(defaultResult.ProjectPath, "frameforge.json")))!;
            Assert.False(defaultManifest["options"]!["initializeGit"]!.GetValue<bool>());

            var gitPlan = ProjectGenerationPlanner.CreatePlan(stored, "LegacyGit", root, options: new(InitializeGit: true));
            Assert.Single(gitPlan.Commands, command => command.Executable == "git");
            Assert.Contains(gitPlan.Tools, tool => tool.Tool == RecipeTool.Git);
            var gitResult = await CreateGenerator().GenerateAsync(gitPlan);
            Assert.True(Directory.Exists(Path.Combine(gitResult.ProjectPath, ".git")));
            Assert.Equal("Bonjour LegacyGit", await File.ReadAllTextAsync(Path.Combine(gitResult.ProjectPath, "hello.txt")));
            var gitManifest = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(gitResult.ProjectPath, "frameforge.json")))!;
            Assert.True(gitManifest["options"]!["initializeGit"]!.GetValue<bool>());
            Assert.Equal(savedJson, await File.ReadAllTextAsync(savedPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task SavedAndExportedInlineFilesGenerateRealProjectFilesWithoutShellExpansion()
    {
        var root = CreateDirectory();
        try
        {
            var recipe = FrameworkRecipeBuilder.Build("Export réel", "Description conservée", "C#",
                FrameworkRecipeBase.DotnetWebApi,
                [new("docs/échantillon.txt", "Valeur : {{_text}}\nProjet : {{projectName}}"),
                    new("config/data.json", """{"enabled":true,"count":3,"items":[]}"""),
                    new("empty.txt", "")],
                [new("_text", "Valeur littérale", true, false), new("unused", "Définition conservée", false, false)]);
            var store = new LocalFrameworkRecipeStore(Path.Combine(root, "recipes"));
            var savedPath = store.Save(recipe);
            var exportedPath = Path.Combine(root, "exported.json");
            store.Export(store.FindById(recipe.Id)!, exportedPath);
            using var stream = File.OpenRead(exportedPath);
            var reloaded = RecipeLoader.Load(stream);
            Assert.Equal(recipe.Steps, reloaded.Steps);
            Assert.Equal(recipe.Variables, reloaded.Variables);
            Assert.Equal(recipe.Metadata, reloaded.Metadata);
            Assert.Equal(File.ReadAllBytes(savedPath), File.ReadAllBytes(exportedPath));
            const string text = "é \"quote\" \\path $1 $(not-executed) {{literal}}\r\nline 2";
            var plan = ProjectGenerationPlanner.CreatePlan(reloaded, "InlineDemo", root,
                variableValues: new Dictionary<string, string> { ["_text"] = text });
            var result = await CreateGenerator().GenerateAsync(plan);
            Assert.Equal($"Valeur : {text}\nProjet : InlineDemo",
                await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "docs", "échantillon.txt")));
            Assert.Equal("""{"enabled":true,"count":3,"items":[]}""",
                await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "config", "data.json")));
            Assert.Equal("", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "empty.txt")));
            var actualFiles = Directory.EnumerateFiles(result.ProjectPath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(result.ProjectPath, path)).Order(StringComparer.Ordinal);
            Assert.Equal(plan.Files.Select(file => file.Path).Order(StringComparer.Ordinal), actualFiles);
            await Assert.ThrowsAsync<IOException>(() => CreateGenerator().GenerateAsync(plan));
            Assert.Equal($"Valeur : {text}\nProjet : InlineDemo",
                await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "docs", "échantillon.txt")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ListLoadsPersistedRecipesAndRejectsDuplicateIdsWithoutChangingFiles()
    {
        var root = CreateDirectory();
        try
        {
            var store = new LocalFrameworkRecipeStore(Path.Combine(root, "recipes"));
            Assert.Empty(store.List());
            var recipe = Recipe();
            var path = store.Save(recipe);
            Assert.Equal(recipe.Id, Assert.Single(store.List()).Id);
            File.Copy(path, Path.Combine(root, "recipes", "duplicate.json"));

            Assert.Throws<InvalidDataException>(() => store.List());
            Assert.Equal(2, Directory.EnumerateFiles(Path.Combine(root, "recipes")).Count());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveAndExportRefuseExistingFilesAndCaseInsensitiveIds()
    {
        var root = CreateDirectory();
        try
        {
            var store = new LocalFrameworkRecipeStore(Path.Combine(root, "recipes"));
            var recipe = Recipe();
            var path = store.Save(recipe);
            var contents = File.ReadAllBytes(path);
            File.Move(path, Path.Combine(root, "recipes", "RENAMED.JSON"));

            Assert.Throws<IOException>(() => store.Save(recipe));
            Assert.NotNull(store.FindById(recipe.Id.ToUpperInvariant()));
            var export = Path.Combine(root, "keep.json");
            File.WriteAllText(export, "preserve");
            Assert.Throws<IOException>(() => store.Export(recipe, export));
            Assert.Equal("preserve", File.ReadAllText(export));
            Assert.Equal(contents, File.ReadAllBytes(Path.Combine(root, "recipes", "RENAMED.JSON")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveAndExportRejectSymbolicLinkAncestorsAndDanglingLinks()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var root = CreateDirectory();
        try
        {
            var real = Path.Combine(root, "real");
            Directory.CreateDirectory(real);
            var link = Path.Combine(root, "link");
            Directory.CreateSymbolicLink(link, real);
            var recipe = Recipe();
            var store = new LocalFrameworkRecipeStore(Path.Combine(link, "nested", "recipes"));
            Assert.Throws<IOException>(() => store.Save(recipe));
            Assert.False(Directory.Exists(Path.Combine(real, "nested")));
            Assert.Throws<IOException>(() => store.Export(recipe, Path.Combine(link, "export.json")));
            Assert.False(File.Exists(Path.Combine(real, "export.json")));

            var dangling = Path.Combine(root, "dangling.json");
            File.CreateSymbolicLink(dangling, Path.Combine(root, "missing.json"));
            Assert.Throws<IOException>(() => store.Export(recipe, dangling));
            Assert.False(File.Exists(Path.Combine(root, "missing.json")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static RecipeDefinition Recipe() =>
        FrameworkRecipeBuilder.Build("Local recipe", "Description", "TypeScript", FrameworkRecipeBase.React,
            [new("custom.txt", "texte")], []);

    private static string CreateDirectory()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-inline-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }

    private static LocalProjectGenerator CreateGenerator() =>
        new(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "global.json")));
}
