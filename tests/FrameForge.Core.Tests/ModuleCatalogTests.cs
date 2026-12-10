using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ModuleCatalogTests
{
    [Fact]
    public void LoadDirectory_LoadsModulesThatCanBeResolved()
    {
        using var frameworksStream = File.OpenRead(
            Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json"));
        var frameworks = FrameworkCatalog.Load(frameworksStream);
        var moduleDirectory = Path.Combine(AppContext.BaseDirectory, "catalog", "modules");
        var catalog = ModuleCatalog.LoadDirectory(moduleDirectory, frameworks);

        var module = catalog.FindById("db");
        Assert.NotNull(module);
        var result = ModuleDependencyResolver.Resolve(catalog.Modules, "asp-net-core", ["db"]);

        Assert.Equal(ModuleLoader.CurrentSchemaVersion, module.SchemaVersion);
        Assert.Equal("console-logging", catalog.FindById("CONSOLE-LOGGING")?.Id);
        Assert.True(result.Succeeded);
        var package = Assert.Single(module.Operations, operation =>
            operation.Kind == ModuleOperationKind.AddPackageReference);
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", package.Target);
        Assert.Contains(module.Operations, operation =>
            operation.Kind == ModuleOperationKind.CreateFile
            && operation.Target == "FrameForge/PostgresData.cs");
        Assert.NotNull(catalog.FindById("sqlite"));
        Assert.NotNull(catalog.FindById("redis"));
        Assert.NotNull(catalog.FindById("docker"));
        Assert.NotNull(catalog.FindById("gitlab-ci"));
        Assert.NotNull(catalog.FindById("github-actions"));
        Assert.NotNull(catalog.FindById("tests"));
        Assert.NotNull(catalog.FindById("quality"));
        Assert.NotNull(catalog.FindById("documentation"));
        Assert.NotNull(catalog.FindById("observability"));
    }

    [Fact]
    public void LoadEmbedded_IncludesPackagedModuleDefinitions()
    {
        var catalog = ModuleCatalog.LoadEmbedded();

        Assert.NotEmpty(catalog.Modules);
        Assert.NotNull(catalog.FindById("console-logging"));
        Assert.NotNull(catalog.FindById("db"));
        Assert.NotNull(catalog.FindById("sqlite"));
        Assert.NotNull(catalog.FindById("redis"));
        Assert.NotNull(catalog.FindById("docker"));
        Assert.NotNull(catalog.FindById("gitlab-ci"));
        Assert.NotNull(catalog.FindById("github-actions"));
        Assert.NotNull(catalog.FindById("tests"));
        Assert.NotNull(catalog.FindById("quality"));
        Assert.NotNull(catalog.FindById("documentation"));
        Assert.NotNull(catalog.FindById("observability"));
    }

    [Fact]
    public void ModuleSchemaIsValidJsonAndTracksTheLoaderVersion()
    {
        var schemaPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "schema", "module.schema.json"));
        using var document = JsonDocument.Parse(File.ReadAllText(schemaPath));

        Assert.Equal(ModuleLoader.CurrentSchemaVersion,
            document.RootElement.GetProperty("properties").GetProperty("schemaVersion")
                .GetProperty("const").GetInt32());
    }

    [Theory]
    [InlineData("""{"schemaVersion":1,"id":"console-logging","name":"Logging","description":"Adds logging.","supportedFrameworkIds":["asp-net-core"],"dependencies":[],"conflictsWith":[],"operations":[],"unexpected":true}""")]
    [InlineData("""{"schemaVersion":1,"schemaVersion":1,"id":"console-logging","name":"Logging","description":"Adds logging.","supportedFrameworkIds":["asp-net-core"],"dependencies":[],"conflictsWith":[],"operations":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"console-logging","name":"Logging","description":"Adds logging.","supportedFrameworkIds":["asp-net-core"],"dependencies":[],"conflictsWith":[],"operations":[{"kind":"run-command","target":"dotnet","value":"unsafe"}]}""")]
    [InlineData("""{"schemaVersion":1,"id":"console-logging","name":"Logging","description":"Adds logging.","supportedFrameworkIds":["asp-net-core"],"dependencies":[],"conflictsWith":[],"operations":[{"kind":"createFile","target":"../outside","value":"unsafe"}]}""")]
    [InlineData("""{"schemaVersion":1,"id":"console-logging","name":"Logging","description":"Adds logging.","supportedFrameworkIds":["asp-net-core"],"dependencies":[],"conflictsWith":[],"operations":[{"kind":"createFile","target":"Dockerfile","value":"unsafe\u001b"}]}""")]
    [InlineData("""{"schemaVersion":1,"id":"console-logging","name":"Logging","description":"Adds logging.","supportedFrameworkIds":["asp-net-core"],"dependencies":[],"conflictsWith":[],"operations":[{"kind":"setConfigurationValue","target":"Logging::LogLevel","value":"Information"}]}""")]
    [InlineData("""{"schemaVersion":1,"id":"../outside","name":"Logging","description":"Adds logging.","supportedFrameworkIds":["asp-net-core"],"dependencies":[],"conflictsWith":[],"operations":[]}""")]
    public void Load_RejectsUnknownFieldsMalformedOrUnsafeDefinitions(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<JsonException>(() => ModuleLoader.Load(stream));
    }

    [Fact]
    public void Load_RejectsOversizedDefinitions()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(new string(' ', 1_048_577)));

        Assert.Throws<JsonException>(() => ModuleLoader.Load(stream));
    }

    [Fact]
    public void LoadDirectory_RejectsUnknownFrameworkAndModuleReferences()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            using var frameworksStream = File.OpenRead(
                Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json"));
            var frameworks = FrameworkCatalog.Load(frameworksStream);
            var modulePath = Path.Combine(directory, "module.json");
            var module = JsonNode.Parse(File.ReadAllText(SampleModulePath()))!.AsObject();
            module["supportedFrameworkIds"] = new JsonArray("missing-framework");
            File.WriteAllText(modulePath, module.ToJsonString());

            Assert.Throws<InvalidDataException>(() => ModuleCatalog.LoadDirectory(directory, frameworks));

            module["supportedFrameworkIds"] = new JsonArray("asp-net-core");
            module["dependencies"] = new JsonArray("missing-module");
            File.WriteAllText(modulePath, module.ToJsonString());

            Assert.Throws<InvalidDataException>(() => ModuleCatalog.LoadDirectory(directory, frameworks));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void LoadDirectory_RejectsDuplicateModuleIdentifiers()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            using var frameworksStream = File.OpenRead(
                Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json"));
            var frameworks = FrameworkCatalog.Load(frameworksStream);
            var moduleJson = File.ReadAllText(SampleModulePath());
            File.WriteAllText(Path.Combine(directory, "first.json"), moduleJson);
            File.WriteAllText(Path.Combine(directory, "second.json"), moduleJson);

            Assert.Throws<InvalidDataException>(() => ModuleCatalog.LoadDirectory(directory, frameworks));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string SampleModulePath() =>
        Path.Combine(AppContext.BaseDirectory, "catalog", "modules", "console-logging.json");

    private static string CreateTemporaryDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"frameforge-modules-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }
}
