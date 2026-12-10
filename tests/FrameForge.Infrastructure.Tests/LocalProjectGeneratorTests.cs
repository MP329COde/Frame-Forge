using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalProjectGeneratorTests
{
    [Fact]
    public void ProcessCommandResolver_UsesNodeAndNpmCliOnWindowsWithoutShell()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var nodeDirectory = Path.Combine(root, "node runtime");
            var npmDirectory = Path.Combine(root, "npm install");
            var npmCliPath = Path.Combine(npmDirectory, "node_modules", "npm", "bin", "npm-cli.js");
            Directory.CreateDirectory(Path.GetDirectoryName(npmCliPath)!);
            Directory.CreateDirectory(nodeDirectory);
            File.WriteAllText(Path.Combine(nodeDirectory, "node.exe"), string.Empty);
            File.WriteAllText(npmCliPath, string.Empty);

            var command = ProcessCommandResolver.ResolveWindowsNpm(
                [nodeDirectory, npmDirectory],
                ["--version"]);

            Assert.Equal(Path.Combine(nodeDirectory, "node.exe"), command.Executable);
            Assert.Equal([npmCliPath, "--version"], command.Arguments);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public void ProcessCommandResolver_ReportsMissingNpmCli()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            File.WriteAllText(Path.Combine(root, "node.exe"), string.Empty);

            var error = Assert.Throws<FileNotFoundException>(() =>
                ProcessCommandResolver.ResolveWindowsNpm([root], ["--version"]));

            Assert.Contains("npm-cli.js", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_CreatesWebApiAndManifestWithoutRestoringPackages()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var generator = CreateGenerator();
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "DemoApi", root);
            var progress = new RecordingProgress<ProjectGenerationOutput>();

            var result = await generator.GenerateAsync(plan, progress: progress);
            var projectFilePath = Path.Combine(result.ProjectPath, "DemoApi.csproj");
            var sourceFilePath = Path.Combine(result.ProjectPath, "Program.cs");
            var manifestPath = Path.Combine(result.ProjectPath, "frameforge.json");

            Assert.True(File.Exists(projectFilePath));
            Assert.True(File.Exists(sourceFilePath));
            Assert.True(File.Exists(manifestPath));
            Assert.False(Directory.Exists(Path.Combine(result.ProjectPath, ".git")));
            Assert.False(File.Exists(Path.Combine(result.ProjectPath, "LICENSE")));
            var actualFiles = Directory.EnumerateFiles(result.ProjectPath, "*", SearchOption.AllDirectories)
                .Where(path => !Path.GetRelativePath(result.ProjectPath, path)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .StartsWith(".git/", StringComparison.Ordinal))
                .Select(path => Path.GetRelativePath(result.ProjectPath, path)
                    .Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal)
                .ToArray();
            var plannedFiles = plan.Files
                .Select(file => file.Path.Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(plannedFiles, actualFiles);
            Assert.Contains("<TargetFramework>net10.0</TargetFramework>", await File.ReadAllTextAsync(projectFilePath));

            await using var manifestStream = File.OpenRead(manifestPath);
            var manifest = await JsonSerializer.DeserializeAsync<FrameForgeProjectManifest>(
                manifestStream,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));

            Assert.NotNull(manifest);
            Assert.Equal(1, manifest.SchemaVersion);
            Assert.Equal("asp-net-core", manifest.TemplateId);
            Assert.Empty(manifest.Modules);
            Assert.Equal("DemoApi", manifest.Variables["projectName"]);
            Assert.NotEmpty(progress.Entries);
            Assert.Contains(progress.Entries, entry =>
                entry.Stream == ProjectGenerationOutputStream.StandardOutput);
            Assert.DoesNotContain(
                Directory.GetDirectories(root),
                path => Path.GetFileName(path).StartsWith(".DemoApi.frameforge-", StringComparison.Ordinal));
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_AppliesExplicitOptionsAndPersistsThem()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
            var options = new ProjectGenerationOptions(true, "controllers", "MIT", "Équipe Exemple", "2026");
            var plan = ProjectGenerationPlanner.CreatePlan(recipe, "DemoOptions", root, options: options);
            var result = await CreateGenerator().GenerateAsync(plan);

            Assert.True(Directory.Exists(Path.Combine(result.ProjectPath, ".git")));
            Assert.True(File.Exists(Path.Combine(result.ProjectPath, "Controllers", "WeatherForecastController.cs")));
            Assert.Contains("MapControllers()", await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "Program.cs")));
            var license = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "LICENSE"));
            Assert.Equal(Assert.Single(plan.Files, file => file.Path == "LICENSE").Content, license);
            Assert.StartsWith("MIT License\n\nCopyright (c) 2026 Équipe Exemple\n\n", license);
            var manifest = JsonSerializer.Deserialize<FrameForgeProjectManifest>(
                await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "frameforge.json")),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.Equal(options, manifest?.Options);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_RefusesExistingDestinationWithoutChangingIt()
    {
        var root = CreateTemporaryDirectory();
        var target = Path.Combine(root, "Existing");
        Directory.CreateDirectory(target);
        var marker = Path.Combine(target, "keep.txt");
        await File.WriteAllTextAsync(marker, "preserve");

        try
        {
            var generator = CreateGenerator();
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "Existing", root);

            await Assert.ThrowsAsync<IOException>(() => generator.GenerateAsync(plan));

            Assert.Equal("preserve", await File.ReadAllTextAsync(marker));
            Assert.DoesNotContain(
                Directory.GetDirectories(root),
                path => Path.GetFileName(path).StartsWith(".Existing.frameforge-", StringComparison.Ordinal));
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_HonorsCancellationBeforeCreatingStagingDirectory()
    {
        var root = CreateTemporaryDirectory();
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync();

        try
        {
            var generator = CreateGenerator();
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "Cancelled", root);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                generator.GenerateAsync(plan, cancellationToken: cancellationSource.Token));

            Assert.Empty(Directory.GetDirectories(root));
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_RequiresExplicitPermissionForNetworkTemplates()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var generator = CreateGenerator();
            var plan = ProjectGenerationPlanner.CreatePlan("react", "WebDemo", root);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                generator.GenerateAsync(plan));

            Assert.Contains("--allow-network", error.Message, StringComparison.Ordinal);
            Assert.Empty(Directory.GetDirectories(root));
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Theory]
    [InlineData("db", "Npgsql.EntityFrameworkCore.PostgreSQL")]
    [InlineData("sqlite", "Microsoft.EntityFrameworkCore.Sqlite")]
    [InlineData("redis", "StackExchange.Redis")]
    public async Task GenerateAsync_AddsModulePackageAndManifestWithoutRestoringPackages(
        string moduleId,
        string packageId)
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "DemoApi",
                root,
                [moduleId]);

            var result = await CreateGenerator().GenerateAsync(plan);
            var projectFilePath = Path.Combine(result.ProjectPath, "DemoApi.csproj");
            var manifestPath = Path.Combine(result.ProjectPath, "frameforge.json");
            var projectFile = await File.ReadAllTextAsync(projectFilePath);
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));

            Assert.Contains(packageId, projectFile, StringComparison.Ordinal);
            Assert.Contains(
                manifest.RootElement.GetProperty("modules").EnumerateArray(),
                module => module.GetString() == moduleId);
            Assert.DoesNotContain(
                Directory.GetDirectories(root),
                path => Path.GetFileName(path).StartsWith(".DemoApi.frameforge-", StringComparison.Ordinal));
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_CreatesDockerFilesFromValidatedModuleOperations()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "DockerDemo",
                root,
                ["docker"]);
            var result = await CreateGenerator().GenerateAsync(plan);
            var dockerfile = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "Dockerfile"));
            var dockerignore = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, ".dockerignore"));

            Assert.Contains("DockerDemo.dll", dockerfile, StringComparison.Ordinal);
            Assert.Contains("USER $APP_UID", dockerfile, StringComparison.Ordinal);
            Assert.Contains("bin/", dockerignore, StringComparison.Ordinal);
            Assert.DoesNotContain("{{projectName}}", dockerfile, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_CreatesGitLabPipelineFromValidatedModuleOperations()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "PipelineDemo",
                root,
                ["gitlab-ci"]);
            var result = await CreateGenerator().GenerateAsync(plan);
            var pipeline = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, ".gitlab-ci.yml"));

            Assert.Contains("dotnet test --no-build --no-restore", pipeline, StringComparison.Ordinal);
            Assert.Contains("npm ci", pipeline, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_CreatesGitHubWorkflowFromValidatedModuleOperations()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "PipelineDemo",
                root,
                ["github-actions"]);
            var result = await CreateGenerator().GenerateAsync(plan);
            var workflow = await File.ReadAllTextAsync(
                Path.Combine(result.ProjectPath, ".github", "workflows", "ci.yml"));

            Assert.Contains("dotnet build --no-restore", workflow, StringComparison.Ordinal);
            Assert.Contains("actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683", workflow, StringComparison.Ordinal);
            Assert.Contains("npm ci && npm run build", workflow, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_CreatesSolutionAndTestProjectFromValidatedModuleOperations()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "TestDemo",
                root,
                ["tests"]);
            var result = await CreateGenerator().GenerateAsync(plan);
            var solution = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "FrameForge.sln"));
            var buildTargets = await File.ReadAllTextAsync(
                Path.Combine(result.ProjectPath, "Directory.Build.targets"));
            var testProject = await File.ReadAllTextAsync(
                Path.Combine(result.ProjectPath, "tests", "FrameForge.Tests", "FrameForge.Tests.csproj"));
            var testSource = await File.ReadAllTextAsync(
                Path.Combine(result.ProjectPath, "tests", "FrameForge.Tests", "GeneratedProjectTests.cs"));

            Assert.Contains("TestDemo.csproj", solution, StringComparison.Ordinal);
            Assert.Contains("<Compile Remove=\"tests/**/*.cs\" />", buildTargets, StringComparison.Ordinal);
            Assert.Contains("IsTestProject", testProject, StringComparison.Ordinal);
            Assert.Contains("TestDemo", testSource, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_CreatesQualityConfigurationFromValidatedModuleOperations()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "QualityDemo",
                root,
                ["quality"]);
            var result = await CreateGenerator().GenerateAsync(plan);
            var props = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "Directory.Build.props"));
            var editorConfig = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, ".editorconfig"));

            Assert.Contains("<Nullable>enable</Nullable>", props, StringComparison.Ordinal);
            Assert.Contains("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>", props, StringComparison.Ordinal);
            Assert.Contains("root = true", editorConfig, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_CreatesFrenchDocumentationFromValidatedModuleOperations()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "DocumentationDemo",
                root,
                ["documentation"]);
            var result = await CreateGenerator().GenerateAsync(plan);
            var readme = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "README.md"));
            var architecture = await File.ReadAllTextAsync(
                Path.Combine(result.ProjectPath, "docs", "ARCHITECTURE.md"));

            Assert.Contains("# DocumentationDemo", readme, StringComparison.Ordinal);
            Assert.Contains("Prérequis", readme, StringComparison.Ordinal);
            Assert.Contains("appsettings.json", architecture, StringComparison.Ordinal);
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    [Fact]
    public async Task GenerateAsync_EnablesAspNetCoreRequestLogsWithoutAddingTelemetry()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core",
                "LogsDemo",
                root,
                ["observability"]);
            var result = await CreateGenerator().GenerateAsync(plan);
            using var settings = JsonDocument.Parse(
                await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "appsettings.json")));
            var logLevels = settings.RootElement.GetProperty("Logging").GetProperty("LogLevel");

            Assert.Equal(
                "Information",
                logLevels.GetProperty("Microsoft.AspNetCore").GetString());
            Assert.Equal(
                "Information",
                logLevels.GetProperty("Microsoft.Hosting.Lifetime").GetString());
            Assert.False(
                settings.RootElement.TryGetProperty(
                    "Logging:LogLevel:Microsoft.AspNetCore",
                    out _));
        }
        finally
        {
            DeleteTemporaryDirectory(root);
        }
    }

    private static LocalProjectGenerator CreateGenerator() =>
        new(Path.Combine(AppContext.BaseDirectory, "global.json"));

    private sealed class RecordingProgress<T> : IProgress<T>
    {
        public List<T> Entries { get; } = [];

        public void Report(T value) => Entries.Add(value);
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"frameforge-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTemporaryDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
