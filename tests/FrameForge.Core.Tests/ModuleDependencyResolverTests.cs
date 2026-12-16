using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ModuleDependencyResolverTests
{
    [Fact]
    public void Resolve_IncludesTransitiveDependenciesInDeterministicOrder()
    {
        var modules = new[]
        {
            Module("app", dependencies: ["storage", "logging"]),
            Module("storage", dependencies: ["common"]),
            Module("logging", dependencies: ["common"]),
            Module("common")
        };

        var result = ModuleDependencyResolver.Resolve(modules, "asp-net-core", ["app"]);

        Assert.True(result.Succeeded);
        Assert.Equal(["common", "logging", "storage", "app"], result.Modules);
        Assert.Equal(
            ["logging", "storage"],
            result.ResolvedModules.Single(module => module.Id == "common").RequiredBy);
    }

    [Fact]
    public void Resolve_ReportsConflictingIncludedModules()
    {
        var modules = new[]
        {
            Module("api", dependencies: ["postgres"]),
            Module("postgres", conflictsWith: ["sqlite"]),
            Module("sqlite")
        };

        var result = ModuleDependencyResolver.Resolve(modules, "asp-net-core", ["api", "sqlite"]);
        var issue = Assert.Single(result.Issues);

        Assert.False(result.Succeeded);
        Assert.Equal(ModuleResolutionIssueKind.Conflict, issue.Kind);
        Assert.Equal(["postgres", "sqlite"], issue.ModuleIds);
        Assert.Contains("postgres", issue.Message);
        Assert.Contains("sqlite", issue.Message);
    }

    [Fact]
    public void Resolve_ReportsUnsupportedFrameworkForDependency()
    {
        var modules = new[]
        {
            Module("app", dependencies: ["desktop-only"]),
            Module("desktop-only", supportedFrameworks: ["avalonia"])
        };

        var result = ModuleDependencyResolver.Resolve(modules, "asp-net-core", ["app"]);
        var issue = Assert.Single(result.Issues);

        Assert.Equal(ModuleResolutionIssueKind.UnsupportedFramework, issue.Kind);
        Assert.Equal(["desktop-only"], issue.ModuleIds);
    }

    [Fact]
    public void Resolve_ReportsDependencyCycle()
    {
        var modules = new[]
        {
            Module("alpha", dependencies: ["beta"]),
            Module("beta", dependencies: ["gamma"]),
            Module("gamma", dependencies: ["alpha"])
        };

        var result = ModuleDependencyResolver.Resolve(modules, "asp-net-core", ["alpha"]);
        var issue = Assert.Single(result.Issues);

        Assert.Equal(ModuleResolutionIssueKind.DependencyCycle, issue.Kind);
        Assert.Equal(["alpha", "beta", "gamma", "alpha"], issue.ModuleIds);
    }

    [Fact]
    public void Resolve_ReportsUnknownRequestedAndDependencyModules()
    {
        var result = ModuleDependencyResolver.Resolve(
            [Module("app", dependencies: ["missing-dependency"])],
            "asp-net-core",
            ["app", "missing-request"]);

        Assert.Equal(2, result.Issues.Count);
        Assert.All(result.Issues, issue => Assert.Equal(ModuleResolutionIssueKind.UnknownModule, issue.Kind));
        Assert.Contains(result.Issues, issue => issue.ModuleIds.SequenceEqual(["missing-request"]));
        Assert.Contains(result.Issues, issue => issue.ModuleIds.SequenceEqual(["app", "missing-dependency"]));
    }

    [Fact]
    public void Resolve_AcceptsModuleMetadataAndDeclarativeOperations()
    {
        var module = Module(
            "app",
            name: "Application module",
            description: "Adds application settings.",
            operations:
            [
                new ModuleOperation(ModuleOperationKind.AddPackageReference, "Example.Package", "1.2.3"),
                new ModuleOperation(ModuleOperationKind.SetConfigurationValue, "app.mode", "production")
            ]);

        var result = ModuleDependencyResolver.Resolve([module], "asp-net-core", ["app"]);

        Assert.True(result.Succeeded);
        Assert.Equal("Application module", module.Name);
        Assert.Equal("Adds application settings.", module.Description);
        Assert.Equal(2, module.Operations.Count);
    }

    [Fact]
    public void Resolve_RejectsMissingModuleMetadata()
    {
        Assert.Throws<ArgumentException>(() =>
            ModuleDependencyResolver.Resolve([Module("app", name: " ")], "asp-net-core", ["app"]));
        Assert.Throws<ArgumentException>(() =>
            ModuleDependencyResolver.Resolve([Module("app", description: "")], "asp-net-core", ["app"]));
    }

    [Fact]
    public void Resolve_RejectsInvalidOperationFieldsAndKinds()
    {
        var invalidOperations = new[]
        {
            new ModuleOperation(ModuleOperationKind.AddPackageReference, "", "1.2.3"),
            new ModuleOperation(ModuleOperationKind.SetConfigurationValue, "app.mode", " "),
            new ModuleOperation((ModuleOperationKind)int.MaxValue, "target", "value")
        };

        foreach (var operation in invalidOperations)
        {
            Assert.Throws<ArgumentException>(() =>
                ModuleDependencyResolver.Resolve(
                    [Module("app", operations: [operation])],
                    "asp-net-core",
                    ["app"]));
        }
    }

    private static ModuleDefinition Module(
        string id,
        string[]? supportedFrameworks = null,
        string[]? dependencies = null,
        string[]? conflictsWith = null,
        string? name = null,
        string? description = null,
        ModuleOperation[]? operations = null) =>
        new(
            id,
            name ?? $"Module {id}",
            description ?? $"Description for {id}.",
            supportedFrameworks ?? ["asp-net-core"],
            dependencies ?? [],
            conflictsWith ?? [],
            operations ?? []);
}
