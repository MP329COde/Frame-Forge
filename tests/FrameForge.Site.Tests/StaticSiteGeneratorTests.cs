using System.Text;
using System.Text.RegularExpressions;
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
    public async Task Generate_CatalogIncludesLabeledSortAndEncodedNames()
    {
        var root = CreateTemporaryDirectory();
        var outputDirectory = Path.Combine(root, "site");
        try
        {
            StaticSiteGenerator.Generate(CreateCatalog("Description", "React & Friends"), outputDirectory);

            var catalogPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "catalogue", "index.html"));
            Assert.Contains("<label>Trier par", catalogPage, StringComparison.Ordinal);
            Assert.Contains("<select data-catalog-sort>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("<option value=\"name-asc\">Nom (A à Z)</option>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("<option value=\"name-desc\">Nom (Z à A)</option>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("data-name=\"React &amp; Friends\"", catalogPage, StringComparison.Ordinal);
            Assert.Contains("data-catalog-count aria-live=\"polite\"", catalogPage, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Generate_ComposerUsesCoreProjectNameLengthLimit()
    {
        var root = CreateTemporaryDirectory();
        var outputDirectory = Path.Combine(root, "site");
        try
        {
            StaticSiteGenerator.Generate(CreateCatalog("Description"), outputDirectory);

            var composerPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "composer", "index.html"));
            var composerScript = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "assets", "composer.js"));
            Assert.Contains("[A-Za-z][A-Za-z0-9._-]&#123;0,63&#125;", composerPage, StringComparison.Ordinal);
            Assert.Contains("[A-Za-z][A-Za-z0-9._-]{0,63}", composerScript, StringComparison.Ordinal);
            Assert.Contains("64 caractères maximum", composerScript, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Generate_CatalogSortKeepsReferenceOnlySupport()
    {
        var root = CreateTemporaryDirectory();
        var outputDirectory = Path.Combine(root, "site");
        try
        {
            StaticSiteGenerator.Generate(CreateCatalog("Description", supportLevel: "reference"), outputDirectory);

            var catalogPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "catalogue", "index.html"));
            var composerPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "composer", "index.html"));
            Assert.Contains($"<span class=\"badge\">{System.Net.WebUtility.HtmlEncode("Référence")}</span>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("data-support=\"Reference\"", composerPage, StringComparison.Ordinal);
            Assert.Contains("data-command=\"npm create vite\"", composerPage, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Generate_ComposerOffersOnlyCompatibleModulesFromCoreCatalog()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var outputDirectory = Path.Combine(root, "site");
            StaticSiteGenerator.Generate(FrameworkCatalog.LoadEmbedded(), outputDirectory);
            var page = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "composer", "index.html"));
            var modules = ModuleCatalog.LoadEmbedded();
            foreach (var frameworkId in new[] { "asp-net-core", "avalonia", "react" })
            {
                var match = Regex.Match(page, $"""<fieldset data-module-group="{frameworkId}"[^>]*>(.*?)</fieldset>""", RegexOptions.Singleline);
                Assert.True(match.Success);
                var ids = Regex.Matches(match.Groups[1].Value, """<input type="checkbox" value="([^"]+)" data-composer-module""")
                    .Select(item => item.Groups[1].Value)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                var expected = modules.Modules
                    .Where(module => module.SupportedFrameworkIds.Contains(frameworkId, StringComparer.OrdinalIgnoreCase))
                    .Select(module => module.Id)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                Assert.Equal(expected, ids);
            }

            Assert.DoesNotContain("data-module-group=\"vue\"", page, StringComparison.Ordinal);
            Assert.Contains("data-baseline=", page, StringComparison.Ordinal);
            Assert.Contains("data-resolution=", page, StringComparison.Ordinal);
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

    private static FrameworkCatalog CreateCatalog(string description, string name = "React", string supportLevel = "experimental")
    {
        var escapedDescription = System.Text.Json.JsonSerializer.Serialize(description);
        var escapedName = System.Text.Json.JsonSerializer.Serialize(name);
        var escapedSupportLevel = System.Text.Json.JsonSerializer.Serialize(supportLevel);
        var json = $$"""
            [{
              "id": "react",
              "name": {{escapedName}},
              "language": "TypeScript",
              "category": "Web",
              "description": {{escapedDescription}},
              "documentationUrl": "https://react.dev/",
              "creationCommand": "npm create vite",
              "supportLevel": {{escapedSupportLevel}}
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
