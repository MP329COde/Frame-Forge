using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ProjectGenerationPlannerTests
{
    [Fact]
    public void CreatePlan_UsesFixedExecutableAndSeparatedArguments()
    {
        var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "Demo", "/tmp/frameforge-output");

        Assert.Equal("dotnet", plan.Executable);
        Assert.Equal("Demo", plan.ProjectName);
        Assert.Equal(Path.Combine(Path.GetFullPath("/tmp/frameforge-output"), "Demo"), plan.TargetPath);
        Assert.Equal(
            [
                "new",
                "webapi",
                "--name",
                "Demo",
                "--output",
                plan.StagingPath,
                "--framework",
                "net10.0",
                "--no-restore"
            ],
            plan.Arguments);
    }

    [Theory]
    [InlineData("../outside", "/tmp")]
    [InlineData("CON", "/tmp")]
    [InlineData("Demo", "")]
    public void CreatePlan_RejectsInvalidInputs(string name, string outputDirectory)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            ProjectGenerationPlanner.CreatePlan("asp-net-core", name, outputDirectory));
    }

    [Fact]
    public void CreatePlan_RejectsTemplatesWithoutExecutableRecipes()
    {
        Assert.Throws<NotSupportedException>(() =>
            ProjectGenerationPlanner.CreatePlan("unknown", "Demo", "/tmp"));
    }

    [Fact]
    public void CreatePlan_MarksAvaloniaAsLocalAndReactAsNetworkDependent()
    {
        var avaloniaPlan = ProjectGenerationPlanner.CreatePlan("avalonia", "DesktopDemo", "/tmp");
        var reactPlan = ProjectGenerationPlanner.CreatePlan("react", "WebDemo", "/tmp");

        Assert.Equal("dotnet", avaloniaPlan.Executable);
        Assert.False(avaloniaPlan.RequiresNetwork);
        Assert.Equal("npm", reactPlan.Executable);
        Assert.True(reactPlan.RequiresNetwork);
        Assert.Contains("--package=create-vite@9.4.0", reactPlan.Arguments);
    }

    [Fact]
    public void CreatePlan_UsesTheEmbeddedRecipeCatalog()
    {
        var catalog = RecipeCatalog.LoadEmbedded();
        var recipe = catalog.FindById("asp-net-core");
        var generator = Assert.IsType<DotnetTemplateGenerator>(recipe?.Generator);

        var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "Demo", "/tmp");

        Assert.Equal(generator.TemplateName, plan.Arguments[1]);
        Assert.Equal(
            generator.ExpectedFiles.Select(file => file.Replace("{projectName}", "Demo", StringComparison.Ordinal)
                .Replace('/', Path.DirectorySeparatorChar)),
            plan.ExpectedFiles);
    }

    [Fact]
    public void CreatePlan_ExplainsAutomaticallyAddedDependencies()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            File.WriteAllText(
                Path.Combine(root, "core-logging.json"),
                ModuleJson("core-logging", "Journalisation de base", []));
            File.WriteAllText(
                Path.Combine(root, "api-logging.json"),
                ModuleJson("api-logging", "Journalisation API", ["core-logging"]));
            using var frameworkStream = File.OpenRead(
                Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json"));
            var frameworkCatalog = FrameworkCatalog.Load(frameworkStream);
            var moduleCatalog = ModuleCatalog.LoadDirectory(root, frameworkCatalog);

            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "Demo",
                root,
                moduleCatalog,
                ["api-logging"]);

            Assert.True(plan.ModuleResolutionSucceeded);
            Assert.Equal(["core-logging", "api-logging"], plan.Modules
                .Select(module => module.Definition.Id));
            var addedModule = plan.Modules[0];
            Assert.True(addedModule.IsAutomaticallyAdded);
            Assert.Equal(["api-logging"], addedModule.RequiredBy);
            Assert.Contains("Journalisation API", addedModule.Explanation, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CreatePlan_ReportsUnknownRequestedModules()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "Demo",
            "/tmp",
            ["unknown-module"]);

        Assert.False(plan.ModuleResolutionSucceeded);
        Assert.Empty(plan.Modules);
        Assert.Contains(plan.ModuleIssues, issue => issue.Kind == ModuleResolutionIssueKind.UnknownModule);
    }

    [Fact]
    public void CreatePlan_IncludesPostgreSqlProviderAndTreatsModuleOperationsAsExecutable()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DatabaseDemo",
            "/tmp",
            ["db"]);

        Assert.Contains(plan.Packages, package =>
            package.PackageId == "Npgsql.EntityFrameworkCore.PostgreSQL"
            && package.Version == "10.0.0"
            && package.Manager == RecipePackageManager.Dotnet);
        Assert.Contains(plan.Files, file =>
            file.Path == "DatabaseDemo.csproj"
            && file.Action == PlannedFileAction.CreateAndModify);
        Assert.Contains(plan.Commands, command =>
            command.Purpose.Contains("Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal)
            && command.Arguments.Contains("Npgsql.EntityFrameworkCore.PostgreSQL"));
        Assert.DoesNotContain(plan.BlockingIssues, issue => issue.Code == "module-operations-unavailable");
        Assert.False(plan.RequiresNetwork);
    }

    [Fact]
    public void CreatePlan_IncludesSqliteProviderForAspNetCore()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DatabaseDemo",
            "/tmp",
            ["sqlite"]);

        Assert.Contains(plan.Packages, package =>
            package.PackageId == "Microsoft.EntityFrameworkCore.Sqlite"
            && package.Version == "10.0.0"
            && package.Manager == RecipePackageManager.Dotnet);
        Assert.DoesNotContain(plan.BlockingIssues, issue => issue.Code == "module-operations-unavailable");
        Assert.False(plan.RequiresNetwork);
    }

    [Fact]
    public void CreatePlan_IncludesRedisClientForAspNetCore()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "CacheDemo",
            "/tmp",
            ["redis"]);

        Assert.Contains(plan.Packages, package =>
            package.PackageId == "StackExchange.Redis"
            && package.Version == "2.13.1"
            && package.Manager == RecipePackageManager.Dotnet);
        Assert.DoesNotContain(plan.BlockingIssues, issue => issue.Code == "module-operations-unavailable");
        Assert.False(plan.RequiresNetwork);
    }

    [Fact]
    public void CreatePlan_AddsDockerFilesWithoutUnresolvedProjectNamePlaceholders()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DockerDemo",
            "/tmp",
            ["docker"]);
        var dockerfile = Assert.Single(plan.Files, file => file.Path == "Dockerfile");
        var dockerContent = Assert.IsType<string>(dockerfile.Content);

        Assert.Equal(PlannedFileAction.Create, dockerfile.Action);
        Assert.Contains("DockerDemo.csproj", dockerContent, StringComparison.Ordinal);
        Assert.Contains("DockerDemo.dll", dockerContent, StringComparison.Ordinal);
        Assert.Contains("USER $APP_UID", dockerContent, StringComparison.Ordinal);
        Assert.DoesNotContain("{{projectName}}", dockerContent, StringComparison.Ordinal);
        Assert.Contains(plan.Files, file => file.Path == ".dockerignore" && file.Content is not null);
    }

    [Fact]
    public void CreatePlan_AddsGitLabPipelineForDotnetAndNodeProjects()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "PipelineDemo",
            "/tmp",
            ["gitlab-ci"]);
        var pipeline = Assert.Single(plan.Files, file => file.Path == ".gitlab-ci.yml");
        var pipelineContent = Assert.IsType<string>(pipeline.Content);

        Assert.Equal(PlannedFileAction.Create, pipeline.Action);
        Assert.Contains("dotnet build --no-restore", pipelineContent, StringComparison.Ordinal);
        Assert.Contains("npm ci", pipelineContent, StringComparison.Ordinal);
    }

    [Fact]
    public void CreatePlan_AddsPinnedGitHubWorkflowForDotnetAndNodeProjects()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "PipelineDemo",
            "/tmp",
            ["github-actions"]);
        var workflow = Assert.Single(plan.Files, file => file.Path.Replace('\\', '/') == ".github/workflows/ci.yml");
        var workflowContent = Assert.IsType<string>(workflow.Content);

        Assert.Equal(PlannedFileAction.Create, workflow.Action);
        Assert.Contains("actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683", workflowContent, StringComparison.Ordinal);
        Assert.Contains("actions/setup-node@49933ea5288caeca8642d1e84afbd3f7d6820020", workflowContent, StringComparison.Ordinal);
        Assert.Contains("npm ci && npm run build", workflowContent, StringComparison.Ordinal);
    }

    [Fact]
    public void CreatePlan_AddsSolutionAndManifestTestProject()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "TestDemo",
            "/tmp",
            ["tests"]);
        var solution = Assert.Single(plan.Files, file => file.Path == "FrameForge.sln");
        var testProject = Assert.Single(
            plan.Files,
            file => file.Path.Replace('\\', '/') == "tests/FrameForge.Tests/FrameForge.Tests.csproj");
        var buildTargets = Assert.Single(plan.Files, file => file.Path == "Directory.Build.targets");
        var testSource = Assert.Single(
            plan.Files,
            file => file.Path.Replace('\\', '/') == "tests/FrameForge.Tests/GeneratedProjectTests.cs");

        Assert.Contains("TestDemo.csproj", Assert.IsType<string>(solution.Content), StringComparison.Ordinal);
        Assert.Contains(
            "<Compile Remove=\"tests/**/*.cs\" />",
            Assert.IsType<string>(buildTargets.Content),
            StringComparison.Ordinal);
        Assert.Contains("FrameForgeGuardSha256SourceLink", buildTargets.Content, StringComparison.Ordinal);
        Assert.Contains("Version=\"2.9.3\"", Assert.IsType<string>(testProject.Content), StringComparison.Ordinal);
        Assert.Contains("TestDemo", Assert.IsType<string>(testSource.Content), StringComparison.Ordinal);
        Assert.DoesNotContain(plan.BlockingIssues, issue => issue.Code == "module-operations-unavailable");
    }

    [Fact]
    public void CreatePlan_AddsNullableAndWarningsAsErrorsQualitySettings()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "QualityDemo",
            "/tmp",
            ["quality"]);
        var props = Assert.Single(plan.Files, file => file.Path == "Directory.Build.props");
        var editorConfig = Assert.Single(plan.Files, file => file.Path == ".editorconfig");
        var propsContent = Assert.IsType<string>(props.Content);

        Assert.Contains("<Nullable>enable</Nullable>", propsContent, StringComparison.Ordinal);
        Assert.Contains("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>", propsContent, StringComparison.Ordinal);
        Assert.Contains("csharp_style_namespace_declarations = file_scoped:warning",
            Assert.IsType<string>(editorConfig.Content),
            StringComparison.Ordinal);
    }

    [Fact]
    public void CreatePlan_AddsFrenchProjectDocumentation()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "DocumentationDemo",
            "/tmp",
            ["documentation"]);
        var readme = Assert.Single(plan.Files, file => file.Path == "README.md");
        var readmeContent = Assert.IsType<string>(readme.Content);
        var architecture = Assert.Single(plan.Files, file => file.Path.Replace('\\', '/') == "docs/ARCHITECTURE.md");

        Assert.Contains("# DocumentationDemo", readmeContent, StringComparison.Ordinal);
        Assert.Contains("Prérequis", readmeContent, StringComparison.Ordinal);
        Assert.Contains("dotnet build --no-restore", readmeContent, StringComparison.Ordinal);
        Assert.Contains("Program.cs", Assert.IsType<string>(architecture.Content), StringComparison.Ordinal);
    }

    [Fact]
    public void CreatePlan_AddsLocalAspNetCoreLoggingConfiguration()
    {
        var plan = ProjectGenerationPlanner.CreatePlan(
            "asp-net-core",
            "LogsDemo",
            "/tmp",
            ["observability"]);
        var settings = Assert.Single(plan.Files, file => file.Path == "appsettings.json");

        Assert.Equal(PlannedFileAction.CreateAndModify, settings.Action);
        Assert.DoesNotContain(plan.BlockingIssues, issue => issue.Code == "module-operations-unavailable");
        Assert.False(plan.RequiresNetwork);
    }

    private static string ModuleJson(string id, string name, string[] dependencies) =>
        $$"""
        {
          "schemaVersion": 1,
          "id": {{System.Text.Json.JsonSerializer.Serialize(id)}},
          "name": {{System.Text.Json.JsonSerializer.Serialize(name)}},
          "description": "Configuration de journalisation.",
          "supportedFrameworkIds": ["asp-net-core"],
          "dependencies": {{System.Text.Json.JsonSerializer.Serialize(dependencies)}},
          "conflictsWith": [],
          "operations": []
        }
        """;

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"frameforge-planner-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
