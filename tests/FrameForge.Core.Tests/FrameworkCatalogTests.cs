using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class FrameworkCatalogTests
{
    [Fact]
    public void LoadAndSearch_FindsFrameworksAcrossFieldsCaseInsensitively()
    {
        using var stream = CreateCatalog(
            Framework("asp-net-core", "ASP.NET Core", "C#", "Web API"),
            Framework("react", "React", "TypeScript", "Interface web"));

        var catalog = FrameworkCatalog.Load(stream);
        var results = catalog.Search("TYPESCRIPT");

        Assert.Single(results);
        Assert.Equal("react", results[0].Id);
    }

    [Fact]
    public void Load_RejectsDuplicateIdentifiers()
    {
        using var stream = CreateCatalog(
            Framework("asp-net-core", "ASP.NET Core", "C#", "Web API"),
            Framework("asp-net-core", "Another framework", "C#", "Web"));

        var error = Assert.Throws<InvalidDataException>(() => FrameworkCatalog.Load(stream));

        Assert.Contains("dupliqué", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("../outside", "https://example.com")]
    [InlineData("Invalid-id", "file:///tmp/docs")]
    [InlineData("asp--net", "https://example.com/docs")]
    public void Load_RejectsUnsafeIdentifiersAndNonHttpDocumentation(string id, string documentationUrl)
    {
        using var stream = CreateCatalog(
            Framework(id, "Example", "C#", "Web API", documentationUrl));

        Assert.Throws<InvalidDataException>(() => FrameworkCatalog.Load(stream));
    }

    [Fact]
    public void FrameworkSchemaIsValidJsonAndDeclaresRequiredMetadata()
    {
        var schemaPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "schema", "framework.schema.json"));
        using var document = JsonDocument.Parse(File.ReadAllText(schemaPath));
        var root = document.RootElement;

        Assert.Equal("https://json-schema.org/draft/2020-12/schema",
            root.GetProperty("$schema").GetString());
        var requiredFields = root.GetProperty("required")
            .EnumerateArray()
            .Select(property => property.GetString())
            .ToHashSet(StringComparer.Ordinal);
        foreach (var field in new[]
        {
            "useCases",
            "strengths",
            "limitations",
            "prerequisites",
            "associatedFrameworkIds",
            "recipeIds"
        })
        {
            Assert.Contains(field, requiredFields);
        }

        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
    }

    [Fact]
    public void FindById_IsCaseInsensitive()
    {
        using var stream = CreateCatalog(
            Framework("asp-net-core", "ASP.NET Core", "C#", "Web API"));

        var catalog = FrameworkCatalog.Load(stream);

        Assert.Equal("asp-net-core", catalog.FindById("ASP-NET-CORE")?.Id);
    }

    [Fact]
    public void LoadAndSearch_UsesExtendedFrameworkMetadata()
    {
        using var stream = CreateCatalog(
            Framework("react", "React", "TypeScript", "Interface web") with
            {
                UseCases = ["interfaces interactives"],
                Strengths = ["écosystème"],
                Limitations = ["rendu côté client"],
                Prerequisites = ["Node.js 20"],
                RecipeIds = ["react"]
            });

        var catalog = FrameworkCatalog.Load(stream);

        Assert.Single(catalog.Search("interactives"));
        Assert.Single(catalog.Search("écosystème"));
        Assert.Single(catalog.Search("côté client"));
        Assert.Single(catalog.Search("Node.js"));
        Assert.Equal(["react"], catalog.FindById("react")?.RecipeIds);
    }

    [Fact]
    public void CatalogEntries_ProvideTheExpandedMetadata()
    {
        using var stream = File.OpenRead(Path.Combine(
            AppContext.BaseDirectory,
            "catalog",
            "frameworks.json"));
        var catalog = FrameworkCatalog.Load(stream);

        foreach (var frameworkId in new[] { "asp-net-core", "avalonia", "react", "fastapi" })
        {
            var framework = Assert.IsType<FrameworkDefinition>(catalog.FindById(frameworkId));

            Assert.NotEmpty(framework.UseCases);
            Assert.NotEmpty(framework.Strengths);
            Assert.NotEmpty(framework.Limitations);
            Assert.NotEmpty(framework.Prerequisites);
            Assert.Contains(framework.Id, framework.RecipeIds);
        }
    }

    [Fact]
    public void CatalogReferenceFrameworksRemainReferenceOnly()
    {
        using var stream = File.OpenRead(Path.Combine(
            AppContext.BaseDirectory,
            "catalog",
            "frameworks.json"));
        var catalog = FrameworkCatalog.Load(stream);
        var recipes = RecipeCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "catalog", "recipes"), catalog);
        var frameworkIds = new[]
        {
            "nextjs",
            "vue",
            "angular",
            "svelte",
            "solidjs",
            "astro",
            "qwik",
            "preact",
            "blazor",
            "nuxt",
            "sveltekit",
            "remix",
            "django",
            "laravel",
            "ruby-on-rails",
            "phoenix",
            "leptos",
            "nestjs",
            "express",
            "fastify",
            "hono",
            "flask",
            "litestar",
            "symfony",
            "axum",
            "actix-web",
            "gin",
            "echo",
            "fiber",
            "spring-boot",
            "quarkus",
            "micronaut",
            "ktor",
            "vapor",
            "tauri",
            "wails",
            "compose-multiplatform",
            "electron",
            "qt",
            "dotnet-maui",
            "jetpack-compose",
            "swiftui",
            "flutter",
            "react-native",
            "expo",
            "ionic",
            "streamlit",
            "gradio",
            "langchain",
            "pytorch",
            "typer",
            "clap",
            "cobra",
            "bevy",
            "godot",
            "monogame",
            "phaser",
            "terraform",
            "ansible",
            "helm",
            "pulumi"
        };

        foreach (var frameworkId in frameworkIds)
        {
            var framework = Assert.IsType<FrameworkDefinition>(catalog.FindById(frameworkId));

            if (framework.RecipeIds.Count > 0)
            {
                Assert.Equal(FrameworkSupportLevel.Experimental, framework.SupportLevel);
                Assert.All(framework.RecipeIds, recipeId =>
                    Assert.Equal(framework.Id, Assert.IsType<RecipeDefinition>(recipes.FindById(recipeId)).FrameworkId));
                continue;
            }

            Assert.Equal(FrameworkSupportLevel.Reference, framework.SupportLevel);
            Assert.Empty(framework.RecipeIds);
            Assert.NotEmpty(framework.UseCases);
            Assert.NotEmpty(framework.Prerequisites);
        }
    }

    [Fact]
    public void Load_ValidatesAssociatedFrameworkReferences()
    {
        using var unknownReference = CreateCatalog(
            Framework("react", "React", "TypeScript", "Interface web") with
            {
                AssociatedFrameworkIds = ["missing"]
            });

        Assert.Throws<InvalidDataException>(() => FrameworkCatalog.Load(unknownReference));

        using var selfReference = CreateCatalog(
            Framework("react", "React", "TypeScript", "Interface web") with
            {
                AssociatedFrameworkIds = ["react"]
            });

        Assert.Throws<InvalidDataException>(() => FrameworkCatalog.Load(selfReference));
    }

    [Fact]
    public void Load_RejectsNullEntries()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("[null]"));

        Assert.Throws<InvalidDataException>(() => FrameworkCatalog.Load(stream));
    }

    [Fact]
    public void Load_RejectsUnknownFields()
    {
        var json = """
            [{
              "id": "react",
              "name": "React",
              "language": "TypeScript",
              "category": "Web",
              "description": "Description",
              "documentationUrl": "https://example.com/docs",
              "creationCommand": "npm create vite",
              "supportLevel": "reference",
              "unexpected": true
            }]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<System.Text.Json.JsonException>(() => FrameworkCatalog.Load(stream));
    }

    private static MemoryStream CreateCatalog(params FrameworkDefinition[] frameworks)
    {
        var options = new System.Text.Json.JsonSerializerOptions
        {
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter<FrameworkSupportLevel>() }
        };
        var json = System.Text.Json.JsonSerializer.Serialize(frameworks, options);
        return new MemoryStream(Encoding.UTF8.GetBytes(json));
    }

    private static FrameworkDefinition Framework(
        string id,
        string name,
        string language,
        string category,
        string documentationUrl = "https://example.com/docs") =>
        new(
            id,
            name,
            language,
            category,
            "Framework description",
            documentationUrl,
            "tool create project",
            FrameworkSupportLevel.Reference);
}
