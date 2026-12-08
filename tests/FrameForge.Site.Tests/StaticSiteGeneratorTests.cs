using System.Text;
using FrameForge.Core;
using FrameForge.Site;

namespace FrameForge.Site.Tests;

public sealed class StaticSiteGeneratorTests
{
    [Fact]
    public async Task Generate_CreatesPagesAndEncodesCatalogContent()
    {
        var root = CreateTemporaryDirectory();
        var outputDirectory = Path.Combine(root, "site");
        try
        {
            StaticSiteGenerator.Generate(CreateCatalog("<script>alert(1)</script>"), outputDirectory);

            Assert.True(File.Exists(Path.Combine(outputDirectory, "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "catalogue", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "composer", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "documentation", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "downloads", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "confidentialite", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "frameworks", "react", "index.html")));

            var frameworkPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "frameworks", "react", "index.html"));
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", frameworkPage, StringComparison.Ordinal);
            Assert.DoesNotContain("<script>alert(1)</script>", frameworkPage, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Generate_RefusesExistingDestinationWithoutChangingIt()
    {
        var root = CreateTemporaryDirectory();
        var outputDirectory = Path.Combine(root, "site");
        Directory.CreateDirectory(outputDirectory);
        var marker = Path.Combine(outputDirectory, "keep.txt");
        File.WriteAllText(marker, "preserve");
        try
        {
            Assert.Throws<IOException>(() => StaticSiteGenerator.Generate(CreateCatalog("Description"), outputDirectory));

            Assert.Equal("preserve", File.ReadAllText(marker));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static FrameworkCatalog CreateCatalog(string description)
    {
        var escapedDescription = System.Text.Json.JsonSerializer.Serialize(description);
        var json = $$"""
            [{
              "id": "react",
              "name": "React",
              "language": "TypeScript",
              "category": "Web",
              "description": {{escapedDescription}},
              "documentationUrl": "https://react.dev/",
              "creationCommand": "npm create vite",
              "supportLevel": "experimental"
            }]
            """;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return FrameworkCatalog.Load(stream);
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"frameforge-site-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
