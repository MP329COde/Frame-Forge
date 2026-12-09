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

        Assert.Equal(Directory.EnumerateFiles(recipeDirectory, "*.json").Count(), recipes.Count);
        Assert.All(recipes, recipe =>
        {
            Assert.Equal(RecipeLoader.CurrentSchemaVersion, recipe.SchemaVersion);
            Assert.Equal(FrameworkSupportLevel.Experimental, recipe.SupportLevel);
            Assert.Empty(recipe.Modules);
            Assert.All(recipe.Steps, step =>
                Assert.True(step is CopyTemplateRecipeStep
                    or CreateFileRecipeStep
                    or SetStructuredValueRecipeStep
                    or InitializeGitRecipeStep));
            Assert.All(recipe.Templates, template => Assert.NotEmpty(template.Files));
            Assert.Contains(recipe.Variables, variable => variable.Id == "projectName" && !variable.Secret);
            using var document = JsonDocument.Parse(JsonSerializer.Serialize(recipe));
            AssertNoCommandProperty(document.RootElement);
            Assert.NotNull(catalog.FindById(recipe.Id));
        });
        Assert.Contains(recipes, recipe => recipe.Generator is DotnetTemplateGenerator);
        Assert.Contains(recipes, recipe => recipe.Generator is CreateViteGenerator);
        Assert.Contains(recipes, recipe => recipe.Generator is DeclarativeFilesGenerator);
        var reactRecipe = catalog.FindById("react")!;
        Assert.Contains(reactRecipe.RequiredTools, requirement => requirement.Tool == RecipeTool.Node);
        Assert.Equal(2, reactRecipe.RequiredTools
            .Single(requirement => requirement.Tool == RecipeTool.Node)
            .VersionRanges.Count);
    }

    [Fact]
    public void DeclarativeGeneratorRejectsExtraFields()
    {
        var json = ValidRecipe("""
            "generator": {
              "kind": "declarative-files",
              "command": "python"
            }
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Fact]
    public void FastApiPlanContainsOnlyDeclarativeFilesAndNoGeneratorCommand()
    {
        var plan = ProjectGenerationPlanner.CreatePlan("fastapi", "Demo-api", ".");

        Assert.IsType<DeclarativeFilesGenerator>(plan.Recipe.Generator);
        Assert.Empty(plan.Executable);
        Assert.Empty(plan.Arguments);
        Assert.Empty(plan.Commands);
        Assert.Empty(plan.Tools);
        Assert.Empty(plan.ExpectedFiles);
        Assert.False(plan.RequiresNetwork);
        Assert.True(plan.IsExecutable);
        Assert.Contains(plan.Files, file => file.Path == Path.Combine("app", "main.py")
            && file.Content!.Contains("FastAPI", StringComparison.Ordinal));
        Assert.Contains(plan.Files, file => file.Path == "requirements.txt"
            && file.Content!.Contains("fastapi==", StringComparison.Ordinal));
        Assert.Contains(plan.Files, file => file.Path == "README.md"
            && file.Content!.Contains("Demo-api", StringComparison.Ordinal));
    }

    [Fact]
    public void DeclarativeGeneratorDoesNotTreatDotnetPackagesAsNpm()
    {
        Assert.Throws<NotSupportedException>(() =>
            ProjectGenerationPlanner.CreatePlan("fastapi", "Demo", ".", ["sqlite"]));
    }

    [Fact]
    public void DeclarativeGeneratorRejectsFileCollisions()
    {
        var recipe = RecipeCatalog.LoadEmbedded().FindById("fastapi")!;
        recipe = recipe with
        {
            Steps = recipe.Steps.Append(new CreateFileRecipeStep("requirements.txt", "unexpected")).ToArray()
        };

        Assert.Throws<InvalidOperationException>(() => ProjectGenerationPlanner.CreatePlan(recipe, "Demo", "."));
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
        var requiredFields = document.RootElement.GetProperty("required")
            .EnumerateArray()
            .Select(property => property.GetString())
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("templates", requiredFields);
        Assert.Contains("steps", requiredFields);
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
    public void Load_RejectsUnknownGeneratorAndStepKinds()
    {
        var invalidGenerator = ValidRecipe("""
            "generator": {
              "kind": "run-script",
              "script": "echo unsafe",
              "expectedFiles": ["Program.cs"]
            }
            """);
        var invalidStep = ValidRecipe("""
            "steps": [
              {
                "kind": "run-command",
                "command": "echo unsafe"
              }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(invalidGenerator));
        Assert.Throws<JsonException>(() => Load(invalidStep));
    }

    [Theory]
    [InlineData("bash")]
    [InlineData("powershell")]
    [InlineData("curl")]
    public void Load_RejectsRecipesDeclaringUnapprovedExecutableTools(string tool)
    {
        var serializedTool = JsonSerializer.Serialize(tool);
        var json = ValidRecipe($$"""
            "requiredTools": [
              { "tool": {{serializedTool}}, "versionRanges": [] }
            ],
            "steps": [
              {
                "kind": "run-executable",
                "tool": {{serializedTool}},
                "arguments": ["-c", "echo unsafe"],
                "timeoutSeconds": 10,
                "requiresNetwork": false
              }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Fact]
    public void Load_RejectsControlCharactersInExecutableArguments()
    {
        var json = ValidRecipe("""
            "steps": [
              {
                "kind": "run-executable",
                "tool": "dotnet",
                "arguments": ["new\nwebapi"],
                "timeoutSeconds": 10,
                "requiresNetwork": false
              }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Theory]
    [InlineData("""{"kind":"add-package-reference","manager":"dotnet","packageId":"Serilog","version":"1.0.0"}""")]
    [InlineData("""{"kind":"set-structured-value","filePath":"appsettings.json","format":"json","key":"Logging:LogLevel:Default","value":"Information"}""")]
    [InlineData("""{"kind":"set-structured-value","filePath":"app.config","format":"xml","key":"logging.level","value":"Information"}""")]
    [InlineData("""{"kind":"set-structured-value","filePath":"config.yaml","format":"yaml","key":"logging.level","value":"Information"}""")]
    [InlineData("""{"kind":"set-structured-value","filePath":"config.toml","format":"toml","key":"logging.level","value":"Information"}""")]
    public void Load_AcceptsOnlyTypedDeclarativeSteps(string step)
    {
        var json = ValidRecipe($$"""
            "steps": [{{step}}]
            """);

        Assert.Single(Load(json).Steps);
    }

    [Fact]
    public void Load_PreservesToolRangesTemplatesAndStepOrder()
    {
        var json = ValidRecipe("""
            "requiredTools": [
              {
                "tool": "dotnet",
                "versionRanges": [
                  {
                    "minimumVersion": "10.0.100",
                    "maximumVersion": "11.0.0",
                    "includeMinimum": true,
                    "includeMaximum": false
                  }
                ]
              },
              { "tool": "git", "versionRanges": [] }
            ],
            "templates": [
              {
                "id": "base-files",
                "files": [
                  { "sourcePath": "templates/readme.md", "destinationPath": "README.md" }
                ]
              }
            ],
            "steps": [
              { "kind": "copy-template", "templateId": "base-files", "destinationPath": "docs" },
              {
                "kind": "run-executable",
                "tool": "dotnet",
                "arguments": ["restore"],
                "timeoutSeconds": 120,
                "requiresNetwork": false
              },
              { "kind": "initialize-git" }
            ]
            """);

        var recipe = Load(json);

        Assert.Equal("10.0.100", Assert.Single(recipe.RequiredTools
            .Single(requirement => requirement.Tool == RecipeTool.Dotnet).VersionRanges).MinimumVersion);
        Assert.Equal("base-files", Assert.Single(recipe.Templates).Id);
        Assert.Collection(
            recipe.Steps,
            step => Assert.IsType<CopyTemplateRecipeStep>(step),
            step => Assert.IsType<RunExecutableRecipeStep>(step),
            step => Assert.IsType<InitializeGitRecipeStep>(step));
    }

    [Theory]
    [InlineData("""[{"tool":"dotnet","versionRanges":[{"minimumVersion":"11.0.0","maximumVersion":"10.0.0","includeMinimum":true,"includeMaximum":false}]}]""")]
    [InlineData("""[{"tool":"dotnet","versionRanges":[{"minimumVersion":"v10.0.0","maximumVersion":null,"includeMinimum":true,"includeMaximum":false}]}]""")]
    [InlineData("""[{"tool":"dotnet","versionRanges":[{"minimumVersion":null,"maximumVersion":null,"includeMinimum":true,"includeMaximum":false}]}]""")]
    public void Load_RejectsInvalidToolVersionRanges(string requirements)
    {
        var json = ValidRecipe($$"""
            "requiredTools": {{requirements}}
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Theory]
    [InlineData("../outside.md", "README.md")]
    [InlineData("templates/readme.md", "../outside.md")]
    public void Load_RejectsUnsafeTemplatePaths(string sourcePath, string destinationPath)
    {
        var json = ValidRecipe($$"""
            "templates": [
              {
                "id": "base-files",
                "files": [
                  {
                    "sourcePath": {{JsonSerializer.Serialize(sourcePath)}},
                    "destinationPath": {{JsonSerializer.Serialize(destinationPath)}}
                  }
                ]
              }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Fact]
    public void Load_RejectsPathTraversalInStructuredFileStep()
    {
        var json = ValidRecipe("""
            "steps": [
              {
                "kind": "set-structured-value",
                "filePath": "../appsettings.json",
                "format": "json",
                "key": "Logging:LogLevel:Default",
                "value": "Information"
              }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(json));
    }

    [Fact]
    public void Load_RejectsStepsUsingUndeclaredToolsOrTemplates()
    {
        var missingTool = ValidRecipe("""
            "steps": [
              { "kind": "initialize-git" }
            ]
            """);
        var missingTemplate = ValidRecipe("""
            "steps": [
              { "kind": "copy-template", "templateId": "missing", "destinationPath": "docs" }
            ]
            """);

        Assert.Throws<JsonException>(() => Load(missingTool));
        Assert.Throws<JsonException>(() => Load(missingTemplate));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3601)]
    public void Load_RejectsExecutableStepsWithUnsafeTimeout(int timeoutSeconds)
    {
        var json = ValidRecipe($$"""
            "steps": [
              {
                "kind": "run-executable",
                "tool": "dotnet",
                "arguments": ["restore"],
                "timeoutSeconds": {{timeoutSeconds}},
                "requiresNetwork": false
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

    private static void AssertNoCommandProperty(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                Assert.False(string.Equals(property.Name, "command", StringComparison.OrdinalIgnoreCase));
                AssertNoCommandProperty(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                AssertNoCommandProperty(item);
            }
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
              "requiredTools": [
                { "tool": "dotnet", "versionRanges": [] }
              ],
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
              "templates": [],
              "steps": []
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
