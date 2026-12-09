using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class TauriGenerationTests
{
    [Theory]
    [InlineData("Demo-app")]
    [InlineData("Demo.123")]
    public async Task GeneratesLocalApplicationWithoutCommandsAndRefusesOverwrite(string projectName)
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"tauri-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan("tauri", projectName, root);
            Assert.Empty(plan.Commands);
            var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));
            var result = await generator.GenerateAsync(plan);
            Assert.Empty(result.StandardOutput);
            Assert.Empty(result.StandardError);
            var actual = Directory.EnumerateFiles(result.ProjectPath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(result.ProjectPath, path))
                .Order(StringComparer.Ordinal);
            Assert.Equal(plan.Files.Select(file => file.Path).Order(StringComparer.Ordinal), actual);
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "frameforge.json")));
            Assert.Equal("tauri", manifest.RootElement.GetProperty("templateId").GetString());
            Assert.Equal(projectName, manifest.RootElement.GetProperty("variables").GetProperty("projectName").GetString());

            using var configuration = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "src-tauri", "tauri.conf.json")));
            Assert.Equal("../ui", configuration.RootElement.GetProperty("build").GetProperty("frontendDist").GetString());
            var security = configuration.RootElement.GetProperty("app").GetProperty("security");
            Assert.Empty(security.GetProperty("capabilities").EnumerateArray());
            Assert.Contains("default-src 'self'", security.GetProperty("csp").GetString());
            Assert.Contains("style.css", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "ui", "index.html")));
            Assert.Contains($"# {projectName}", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "README.md")));
            await Assert.ThrowsAsync<IOException>(() => generator.GenerateAsync(plan));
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
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"tauri-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var recipe = RecipeCatalog.LoadEmbedded().FindById("tauri")! with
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
