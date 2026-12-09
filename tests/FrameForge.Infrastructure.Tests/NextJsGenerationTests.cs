using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class NextJsGenerationTests
{
    [Fact]
    public async Task GeneratesOfflineWithoutOverwriteInParentWorkspace()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"nextjs-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var parentManifest = Path.Combine(root, "package.json");
            const string parentContent = """{"private":true,"workspaces":["*"]}""";
            await File.WriteAllTextAsync(parentManifest, parentContent);
            var plan = ProjectGenerationPlanner.CreatePlan("nextjs", "Demo", root);
            var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));
            var result = await generator.GenerateAsync(plan);

            Assert.Empty(result.StandardOutput);
            Assert.Empty(result.StandardError);
            var actual = Directory.EnumerateFiles(result.ProjectPath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(result.ProjectPath, path))
                .Order(StringComparer.Ordinal);
            Assert.Equal(plan.Files.Select(file => file.Path).Order(StringComparer.Ordinal), actual);
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "frameforge.json")));
            Assert.Equal("nextjs", manifest.RootElement.GetProperty("templateId").GetString());
            Assert.Equal("Demo", manifest.RootElement.GetProperty("variables").GetProperty("projectName").GetString());
            Assert.Contains("Bienvenue sur Next.js", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "app", "page.tsx")));
            Assert.DoesNotContain("next/font", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "app", "layout.tsx")));
            Assert.Contains("NEXT_TELEMETRY_DISABLED", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "launcher", "next.mjs")));
            Assert.False(File.Exists(Path.Combine(result.ProjectPath, "package-lock.json")));
            await Assert.ThrowsAsync<IOException>(() => generator.GenerateAsync(plan));
            Assert.Equal(parentContent, await File.ReadAllTextAsync(parentManifest));
            Assert.False(File.Exists(Path.Combine(root, "package-lock.json")));
            Assert.False(Directory.Exists(Path.Combine(root, "node_modules")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
