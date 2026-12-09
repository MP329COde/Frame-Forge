using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalFrameworkRecipeStoreTests
{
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
