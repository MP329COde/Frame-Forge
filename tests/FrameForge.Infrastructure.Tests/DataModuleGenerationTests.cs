using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class DataModuleGenerationTests
{
    [Theory]
    [InlineData("db", "PostgresData.cs", "PostgresDataContext", "UseNpgsql", "Postgres")]
    [InlineData("sqlite", "SqliteData.cs", "SqliteDataContext", "UseSqlite", "Sqlite")]
    [InlineData("redis", "RedisData.cs", "IConnectionMultiplexer", "ConnectionMultiplexer.Connect", "Redis")]
    public async Task GenerateAsync_CreatesAndPlansUsableDataRegistration(
        string module, string file, string service, string provider, string connectionName)
    {
        var root = Path.Combine(AppContext.BaseDirectory, $"data-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            await DisableCentralPackageManagementAsync(root);
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "ExampleApi", root, [module]);
            var relativePath = Path.Combine("FrameForge", file);
            var planned = Assert.Single(plan.Files, item => item.Path == relativePath);
            Assert.Equal(PlannedFileAction.Create, planned.Action);
            Assert.NotNull(planned.Content);

            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"))
                .GenerateAsync(plan);
            var source = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "FrameForge", file));

            Assert.Equal(planned.Content, source);
            Assert.Contains("[assembly: HostingStartup(", source, StringComparison.Ordinal);
            Assert.Contains(service, source, StringComparison.Ordinal);
            Assert.Contains(provider, source, StringComparison.Ordinal);
            Assert.Contains($"GetConnectionString(\"{connectionName}\")", source, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GenerateAsync_AllDataModulesCanBeCombined()
    {
        var root = Path.Combine(AppContext.BaseDirectory, $"data-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            await DisableCentralPackageManagementAsync(root);
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core", "CombinedApi", root, ["db", "sqlite", "redis"]);
            Assert.True(plan.ModuleResolutionSucceeded);
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"))
                .GenerateAsync(plan);

            foreach (var file in new[] { "PostgresData.cs", "SqliteData.cs", "RedisData.cs" })
            {
                Assert.True(File.Exists(Path.Combine(result.ProjectPath, "FrameForge", file)));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static Task DisableCentralPackageManagementAsync(string root) =>
        File.WriteAllTextAsync(
            Path.Combine(root, "Directory.Packages.props"),
            "<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>");
}
