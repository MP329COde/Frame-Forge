using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class RecipeLoaderTests
{
    [Fact]
    public void Load_AcceptsAllCurrentRecipesAndNeverExposesArbitraryCommands()
    {
        var recipeDirectory = Path.Combine(AppContext.BaseDirectory, "catalog", "recipes");
        using var frameworksStream = File.OpenRead(
            Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json"));
        var frameworks = FrameworkCatalog.Load(frameworksStream);
        var catalog = RecipeCatalog.LoadDirectory(recipeDirectory, frameworks);
        var recipes = catalog.Recipes;

        Assert.Equal(3, recipes.Count);
        Assert.All(recipes, recipe =>
        {
            Assert.Equal(RecipeLoader.CurrentSchemaVersion, recipe.SchemaVersion);
            Assert.Equal(FrameworkSupportLevel.Experimental, recipe.SupportLevel);
            Assert.Empty(recipe.Modules);
            Assert.Empty(recipe.Operations);
            Assert.Contains(recipe.Variables, variable => variable.Id == "projectName" && !variable.Secret);
            Assert.DoesNotContain("command", JsonSerializer.Serialize(recipe), StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(catalog.FindById(recipe.Id));
        });
        Assert.Contains(recipes, recipe => recipe.Generator is DotnetTemplateGenerator);
        Assert.Contains(recipes, recipe => recipe.Generator is CreateViteGenerator);
    }

    [Fact]
    public void RecipeSchemaIsValidJsonAndTracksTheLoaderVersion()
    {
        var schemaPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "schema", "recipe.schema.json"));
        using var document = JsonDocument.Parse(File.ReadAllText(schemaPath));

        Assert.Equal("https://json-schema.org/draft/2020-12/schema",
            document.RootElement.GetProperty("$schema").GetString());
        Assert.Equal(RecipeLoader.CurrentSchemaVersion,
            document.RootElement.GetProperty("properties").GetProperty("schemaVersion")
                .GetProperty("const").GetInt32());
    }

    [Theory]
    [InlineData("""{"schemaVersion":2}""")]
    [InlineData("""{"schemaVersion":1,"id":"../outside"}""")]
    [InlineData("""{"schemaVersion":1,"id":"react","id":"other"}""")]
    [InlineData("""{"schemaVersion":1,"id":"react","command":"rm -rf /"}""")]
    public void Load_RejectsUnsupportedSchemaMalformedAndArbitraryFields(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<JsonException>(() => RecipeLoader.Load(stream));
    }

    [Theory]
    [InlineData("../outside.csproj")]
    [InlineData("src/../../outside.csproj")]
    [InlineData("/tmp/outside.csproj")]
    [InlineData("C:/outside.csproj")]
    [InlineData(@"src\outside.csproj")]
    public void Load_RejectsUnsafeExpectedFilePaths(string path)
    {
        var json = ValidRecipe($$"""
            "generator": {
              "kind": "dotnet-template",
              "templateName": "webapi",
              "targetFramework": "net10.0",
              "expectedFiles": [{{JsonSerializer.Serialize(path)}}]
            }
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Fact]
    public void Load_RejectsUnknownGeneratorAndOperationKinds()
    {
        var invalidGenerator = ValidRecipe("""
            "generator": {
              "kind": "run-script",
              "script": "echo unsafe",
              "expectedFiles": ["Program.cs"]
            }
            """);
        var invalidOperation = ValidRecipe("""
            "operations": [
              {
                "kind": "run-command",
                "command": "echo unsafe"
              }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(invalidGenerator));
        Assert.Throws<JsonException>(() => Load(invalidOperation));
    }

    [Theory]
    [InlineData("""{"kind":"add-package-reference","packageId":"Serilog","version":"1.0.0"}""")]
    [InlineData("""{"kind":"set-configuration-value","file":"appsettings.json","key":"Logging:LogLevel:Default","value":"Information"}""")]
    public void Load_AcceptsOnlyTypedDeclarativeOperations(string operation)
    {
        var json = ValidRecipe($$"""
            "operations": [{{operation}}]
            """);

        Assert.Single(Load(json).Operations);
    }

    [Fact]
    public void Load_RejectsPathTraversalInConfigurationOperation()
    {
        var json = ValidRecipe("""
            "operations": [
              {
                "kind": "set-configuration-value",
                "file": "../appsettings.json",
                "key": "Logging:LogLevel:Default",
                "value": "Information"
              }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Fact]
    public void Load_RejectsOversizedRecipes()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string(' ', 1_048_577)));

        Assert.Throws<JsonException>(() => RecipeLoader.Load(stream));
    }

    [Fact]
    public void LoadDirectory_RejectsUnknownFrameworkReferencesAndDuplicateRecipeIds()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"frameforge-recipes-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var unknownFramework = JsonNode.Parse(ValidRecipe(string.Empty))!.AsObject();
            unknownFramework["frameworkId"] = "missing-framework";
            File.WriteAllText(Path.Combine(directory, "unknown.json"), unknownFramework.ToJsonString());

            using var frameworksStream = File.OpenRead(
                Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json"));
            var frameworks = FrameworkCatalog.Load(frameworksStream);
            Assert.Throws<InvalidDataException>(() => RecipeCatalog.LoadDirectory(directory, frameworks));

            File.Delete(Path.Combine(directory, "unknown.json"));
            var validRecipe = ValidRecipe(string.Empty);
            File.WriteAllText(Path.Combine(directory, "first.json"), validRecipe);
            File.WriteAllText(Path.Combine(directory, "second.json"), validRecipe);

            Assert.Throws<InvalidDataException>(() => RecipeCatalog.LoadDirectory(directory, frameworks));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static RecipeDefinition Load(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return RecipeLoader.Load(stream);
    }

    private static string ValidRecipe(string replacement)
    {
        var json = """
            {
              "schemaVersion": 1,
              "id": "asp-net-core",
              "version": "1.0.0",
              "frameworkId": "asp-net-core",
              "name": "ASP.NET Core Web API",
              "supportLevel": "experimental",
              "requiredTools": ["dotnet"],
              "variables": [
                {
                  "id": "projectName",
                  "description": "Nom du projet.",
                  "required": true,
                  "secret": false
                }
              ],
              "modules": [],
              "generator": {
                "kind": "dotnet-template",
                "templateName": "webapi",
                "targetFramework": "net10.0",
                "expectedFiles": ["{projectName}.csproj", "Program.cs"]
              },
              "operations": []
            }
            """;

        var root = JsonNode.Parse(json)!.AsObject();
        var replacementRoot = JsonNode.Parse($"{{{replacement}}}")!.AsObject();
        foreach (var property in replacementRoot)
        {
            root[property.Key] = property.Value?.DeepClone();
        }

        return root.ToJsonString();
    }
}
