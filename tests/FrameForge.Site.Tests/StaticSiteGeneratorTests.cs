using System.Text;
using System.Text.Json;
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
            StaticSiteGenerator.Generate(
                CreateCatalog(
                    "<script>alert(1)</script>",
                    useCases: ["Cas <script>injection</script>"],
                    strengths: ["Rapide & modulaire"],
                    limitations: ["Ne couvre pas <tous les usages>"]),
                outputDirectory);

            Assert.True(File.Exists(Path.Combine(outputDirectory, "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "catalogue", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "composer", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "documentation", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "downloads", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "confidentialite", "index.html")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "frameworks", "react", "index.html")));
            var darkLogo = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "assets", "frameforge-logo-dark.svg"));
            var lightLogo = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "assets", "frameforge-logo-light.svg"));
            var mark = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "assets", "frameforge-mark.svg"));
            Assert.Contains("<svg", darkLogo, StringComparison.Ordinal);
            Assert.Contains("<svg", lightLogo, StringComparison.Ordinal);
            Assert.Contains("<svg", mark, StringComparison.Ordinal);

            var frameworkPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "frameworks", "react", "index.html"));
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", frameworkPage, StringComparison.Ordinal);
            Assert.Contains("../../assets/frameforge-mark.svg", frameworkPage, StringComparison.Ordinal);
            Assert.Contains("../../assets/frameforge-logo-dark.svg", frameworkPage, StringComparison.Ordinal);
            Assert.Contains("../../assets/frameforge-logo-light.svg", frameworkPage, StringComparison.Ordinal);
            Assert.Contains("<h2>Cas d’utilisation</h2>", frameworkPage, StringComparison.Ordinal);
            Assert.Contains("<li>Cas &lt;script&gt;injection&lt;/script&gt;</li>", frameworkPage, StringComparison.Ordinal);
            Assert.Contains("<li>Rapide &amp; modulaire</li>", frameworkPage, StringComparison.Ordinal);
            Assert.Contains("<li>Ne couvre pas &lt;tous les usages&gt;</li>", frameworkPage, StringComparison.Ordinal);
            Assert.DoesNotContain("<script>alert(1)</script>", frameworkPage, StringComparison.Ordinal);
            Assert.DoesNotContain("<script>injection</script>", frameworkPage, StringComparison.Ordinal);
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
            Assert.Contains("<label>Langage", catalogPage, StringComparison.Ordinal);
            Assert.Contains("<select data-catalog-language>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("<option value=\"TypeScript\">TypeScript</option>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("<select data-catalog-sort>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("<a href=\"https://github.com/MP329COde/Frame-Forge\">Dépôt GitHub</a>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("data-theme-toggle aria-label=\"Basculer entre le thème clair et sombre\"", catalogPage, StringComparison.Ordinal);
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
    public async Task Generate_ComposerUsesRecipeMetadataInsteadOfFrameworkIdentifiers()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var outputDirectory = Path.Combine(root, "site");
            var catalog = FrameworkCatalog.LoadEmbedded();
            var recipes = RecipeCatalog.LoadEmbedded();
            StaticSiteGenerator.Generate(catalog, outputDirectory);

            var composerPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "composer", "index.html"));
            var composerScript = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "assets", "composer.js"));
            Assert.DoesNotContain("react", composerScript, StringComparison.OrdinalIgnoreCase);

            foreach (var framework in catalog.Frameworks)
            {
                var recipe = recipes.FindById(framework.Id);
                var requiresNetwork = recipe is not null
                    && (recipe.Generator is CreateViteGenerator
                        || recipe.Steps.OfType<RunExecutableRecipeStep>().Any(step => step.RequiresNetwork)
                        || recipe.Steps.OfType<AddPackageReferenceRecipeStep>()
                            .Any(step => step.Manager == RecipePackageManager.Npm));
                var option = Regex.Match(
                    composerPage,
                    $"""<option value="{Regex.Escape(framework.Id)}"[^>]+>""");

                Assert.True(option.Success);
                Assert.Contains(
                    $"data-requires-network=\"{requiresNetwork.ToString().ToLowerInvariant()}\"",
                    option.Value,
                    StringComparison.Ordinal);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Generate_ReferenceFrameworkDoesNotExposeAnUnverifiedCreationCommand()
    {
        var root = CreateTemporaryDirectory();
        var outputDirectory = Path.Combine(root, "site");
        try
        {
            StaticSiteGenerator.Generate(CreateCatalog("Description", supportLevel: "reference"), outputDirectory);

            var catalogPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "catalogue", "index.html"));
            var composerPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "composer", "index.html"));
            var frameworkPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "frameworks", "react", "index.html"));
            Assert.Contains($"<span class=\"badge\">{System.Net.WebUtility.HtmlEncode("Référence")}</span>", catalogPage, StringComparison.Ordinal);
            Assert.Contains("data-support=\"Reference\"", composerPage, StringComparison.Ordinal);
            Assert.Contains("data-cli-generation=\"false\"", composerPage, StringComparison.Ordinal);
            Assert.Contains("Non vérifié", composerPage, StringComparison.Ordinal);
            Assert.DoesNotContain("data-command=", composerPage, StringComparison.Ordinal);
            Assert.DoesNotContain("Commande déclarative non affichée", composerPage, StringComparison.Ordinal);
            Assert.DoesNotContain("Commande déclarative non affichée", frameworkPage, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Generate_ComposerShowsRecipeRequirementsAndUnverifiedStatusForEveryOperatingSystem()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var outputDirectory = Path.Combine(root, "site");
            StaticSiteGenerator.Generate(FrameworkCatalog.LoadEmbedded(), outputDirectory);
            var composerPage = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "composer", "index.html"));
            var recipes = RecipeCatalog.LoadEmbedded();
            foreach (var frameworkId in new[] { "asp-net-core", "avalonia", "react" })
            {
                var recipe = recipes.FindById(frameworkId);
                Assert.NotNull(recipe);
                var prerequisitePanel = Regex.Match(
                    composerPage,
                    $"""<section data-composer-prerequisites="{frameworkId}" hidden>(.*?)</section>""",
                    RegexOptions.Singleline);
                Assert.True(prerequisitePanel.Success);
                Assert.Contains("Windows : Non vérifié.", prerequisitePanel.Groups[1].Value, StringComparison.Ordinal);
                Assert.Contains("macOS : Non vérifié.", prerequisitePanel.Groups[1].Value, StringComparison.Ordinal);
                Assert.Contains("Linux : Non vérifié.", prerequisitePanel.Groups[1].Value, StringComparison.Ordinal);
                var option = Regex.Match(composerPage, $"""<option value="{frameworkId}"[^>]+>""");
                Assert.True(option.Success);
                Assert.Contains("data-cli-generation=\"true\"", option.Value, StringComparison.Ordinal);
                foreach (var requirement in recipe.RequiredTools)
                {
                    Assert.Contains(System.Net.WebUtility.HtmlEncode(requirement.Tool switch
                    {
                        RecipeTool.Dotnet => "SDK .NET",
                        RecipeTool.Npm => "npm",
                        RecipeTool.Git => "Git",
                        RecipeTool.Node => "Node.js",
                        _ => throw new ArgumentOutOfRangeException()
                    }), prerequisitePanel.Groups[1].Value, StringComparison.Ordinal);
                    foreach (var range in requirement.VersionRanges)
                    {
                        if (range.MinimumVersion is not null)
                        {
                            Assert.Contains(range.MinimumVersion, prerequisitePanel.Groups[1].Value, StringComparison.Ordinal);
                        }

                        if (range.MaximumVersion is not null)
                        {
                            Assert.Contains(range.MaximumVersion, prerequisitePanel.Groups[1].Value, StringComparison.Ordinal);
                        }
                    }
                }
            }

            var vue = Regex.Match(composerPage, """<option value="vue"[^>]+>""");
            Assert.True(vue.Success);
            Assert.Contains("data-cli-generation=\"false\"", vue.Value, StringComparison.Ordinal);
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
    public async Task Generate_CssTracksEveryTokenAndThemeFromSource()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var outputDirectory = Path.Combine(root, "site");
            StaticSiteGenerator.Generate(CreateCatalog("Description"), outputDirectory);
            var css = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "assets", "site.css"));
            using var source = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "design", "tokens.json")));
            var blocks = Regex.Matches(css, @"(?s)(?<![\w-]):root\s*\{([^}]*)\}")
                .Select(match => Regex.Matches(match.Groups[1].Value, @"--([a-z0-9-]+):\s*([^;]+);")
                    .ToDictionary(item => item.Groups[1].Value, item => item.Groups[2].Value.Trim(), StringComparer.Ordinal))
                .ToArray();
            Assert.Equal(4, blocks.Length);
            var themes = new[] { "dark", "light", "contrast" };
            var expected = themes.Select(_ => new Dictionary<string, string>(StringComparer.Ordinal)).ToArray();
            var commonTokenCount = 0;
            foreach (var category in source.RootElement.EnumerateObject()
                .Where(property => property.Name is not ("name" or "version" or "type")))
            {
                foreach (var token in category.Value.GetProperty("tokens").EnumerateArray())
                {
                    var name = token.GetProperty("name").GetString()!;
                    var value = token.GetProperty("value");
                    for (var index = 0; index < themes.Length; index++)
                    {
                        if (value.ValueKind == JsonValueKind.Object)
                        {
                            expected[index].Add(name, ToCss(value.GetProperty(themes[index])));
                        }
                        else if (index == 0)
                        {
                            expected[index].Add(name, ToCss(value));
                            commonTokenCount++;
                        }
                    }
                }
            }

            var type = source.RootElement.GetProperty("type");
            foreach (var family in type.GetProperty("families").EnumerateObject())
            {
                expected[0].Add($"font-family-{family.Name}", ToCss(family.Value));
                commonTokenCount++;
            }

            foreach (var group in type.GetProperty("groups").EnumerateArray())
            {
                foreach (var style in group.GetProperty("styles").EnumerateArray())
                {
                    var prefix = $"type-{style.GetProperty("name").GetString()}";
                    expected[0].Add($"{prefix}-family", $"var(--font-family-{group.GetProperty("family").GetString()})");
                    commonTokenCount++;
                    foreach (var property in style.EnumerateObject().Where(property => property.Name is not ("name" or "usage" or "sample")))
                    {
                        var suffix = Regex.Replace(property.Name, "[A-Z]", match => "-" + match.Value.ToLowerInvariant());
                        expected[0].Add($"{prefix}-{suffix}", ToCss(property.Value));
                        commonTokenCount++;
                    }
                }
            }

            for (var index = 0; index < themes.Length; index++)
            {
                Assert.Equal(expected[index].OrderBy(pair => pair.Key), blocks[index].OrderBy(pair => pair.Key));
            }

            Assert.Empty(blocks[3]);
            Assert.Contains(":root[data-theme=\"dark\"]", css, StringComparison.Ordinal);
            Assert.Contains(":root[data-theme=\"light\"]", css, StringComparison.Ordinal);
            Assert.Equal(expected.Sum(block => block.Count) * 2 + commonTokenCount * 2, Regex.Matches(css, @"--[a-z0-9-]+:\s*[^;]+;").Count);
            Assert.Matches(@"(?s)@media \(prefers-color-scheme: light\)\s*\{\s*:root\s*\{\s*color-scheme: light;", css);
            Assert.Matches(@"(?s)@media \(prefers-contrast: more\)\s*\{\s*:root\s*\{\s*color-scheme: dark;", css);
            Assert.True(css.IndexOf("@media (prefers-color-scheme: light)", StringComparison.Ordinal)
                < css.IndexOf("@media (prefers-contrast: more)", StringComparison.Ordinal));
            Assert.Contains(".button.primary { background: var(--brand); color: var(--on-brand);", css, StringComparison.Ordinal);
            Assert.Contains(".text-link { color: var(--brand-text); }", css, StringComparison.Ordinal);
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

    private static string ToCss(JsonElement value)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        return text.StartsWith('{') && text.EndsWith('}') ? $"var(--{text[1..^1]})" : text;
    }

    private static FrameworkCatalog CreateCatalog(
        string description,
        string name = "React",
        string supportLevel = "experimental",
        string[]? useCases = null,
        string[]? strengths = null,
        string[]? limitations = null)
    {
        var escapedDescription = System.Text.Json.JsonSerializer.Serialize(description);
        var escapedName = System.Text.Json.JsonSerializer.Serialize(name);
        var escapedSupportLevel = System.Text.Json.JsonSerializer.Serialize(supportLevel);
        var escapedUseCases = System.Text.Json.JsonSerializer.Serialize(useCases ?? Array.Empty<string>());
        var escapedStrengths = System.Text.Json.JsonSerializer.Serialize(strengths ?? Array.Empty<string>());
        var escapedLimitations = System.Text.Json.JsonSerializer.Serialize(limitations ?? Array.Empty<string>());
        var json = $$"""
            [{
              "id": "react",
              "name": {{escapedName}},
              "language": "TypeScript",
              "category": "Web",
              "description": {{escapedDescription}},
              "useCases": {{escapedUseCases}},
              "strengths": {{escapedStrengths}},
              "limitations": {{escapedLimitations}},
              "documentationUrl": "https://react.dev/",
              "creationCommand": "Commande déclarative non affichée",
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
