using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class FastApiGenerationTests
{
    [Fact]
    public async Task GeneratesOnlyPlannedFilesWithoutCommandsAndRefusesOverwrite()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"fastapi-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan("fastapi", "Demo-api", root);
            var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));
            var result = await generator.GenerateAsync(plan);
            Assert.Empty(result.StandardOutput);
            Assert.Empty(result.StandardError);
            var actual = Directory.EnumerateFiles(result.ProjectPath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(result.ProjectPath, path))
                .Order(StringComparer.Ordinal);
            Assert.Equal(plan.Files.Select(file => file.Path).Order(StringComparer.Ordinal), actual);
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "frameforge.json")));
            Assert.Equal("fastapi", manifest.RootElement.GetProperty("templateId").GetString());
            Assert.Equal("Demo-api", manifest.RootElement.GetProperty("variables").GetProperty("projectName").GetString());
            await Assert.ThrowsAsync<IOException>(() => generator.GenerateAsync(plan));
            Assert.Contains("FastAPI", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "app", "main.py")));
            Assert.Single(Directory.GetDirectories(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FailedDeclarativeGenerationCleansStaging()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"fastapi-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var recipe = RecipeCatalog.LoadEmbedded().FindById("fastapi")! with
            {
                Steps = [new SetStructuredValueRecipeStep("missing.json", RecipeFileFormat.Json, "key", "value")]
            };
            var plan = ProjectGenerationPlanner.CreatePlan(recipe, "Demo", root);
            await Assert.ThrowsAsync<IOException>(() =>
                new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json")).GenerateAsync(plan));
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
