using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class UserPackagePlanTests
{
    private static readonly string Out = Path.Combine(Path.GetTempPath(), "frameforge-output");

    private static ProjectGenerationOptions With(params UserPackageRequest[] packages) =>
        new(Packages: packages);

    private static ProjectGenerationPlan Plan(string recipeId, string name, params UserPackageRequest[] packages) =>
        ProjectGenerationPlanner.CreatePlan(
            RecipeCatalog.LoadEmbedded().FindById(recipeId)!, name, Out, options: With(packages));

    [Fact]
    public void ReactPlanListsNpmPackagesCommandsLockfileAndRisks()
    {
        var plan = Plan("react", "WebDemo",
            new UserPackageRequest("left-pad", "1.3.0"),
            new UserPackageRequest("@storybook/react-vite", "11.0.6", IsDevelopment: true));

        Assert.Contains(plan.Packages, package => package.PackageId == "left-pad"
            && package.Source == "Demandé par l'utilisateur" && package.Manager == RecipePackageManager.Npm);
        Assert.Contains(plan.Packages, package => package.PackageId == "@storybook/react-vite"
            && package.Source.Contains("développement", StringComparison.Ordinal));
        var production = plan.Commands.Single(command => command.Arguments.Contains("left-pad@1.3.0"));
        Assert.Equal("npm", production.Executable);
        Assert.True(production.RequiresNetwork);
        Assert.Contains("--ignore-scripts", production.Arguments);
        Assert.Contains("--package-lock-only", production.Arguments);
        Assert.DoesNotContain("--save-dev", production.Arguments);
        var development = plan.Commands.Single(command => command.Arguments.Contains("@storybook/react-vite@11.0.6"));
        Assert.Contains("--save-dev", development.Arguments);
        Assert.Contains(plan.Files, file => file.Path == "package.json" && file.Action == PlannedFileAction.CreateAndModify);
        Assert.Contains(plan.Files, file => file.Path == "package-lock.json");
        Assert.Contains(plan.NetworkAccesses, access => access.Contains("left-pad@1.3.0", StringComparison.Ordinal));
        Assert.True(plan.RequiresNetwork);
        Assert.Contains(plan.Risks, risk => risk.Message.Contains("--ignore-scripts", StringComparison.Ordinal));
        Assert.Equal(2, plan.Options.Packages!.Count);
    }

    [Fact]
    public void AspNetCorePlanAddsNuGetReferenceWithoutNetwork()
    {
        var plan = Plan("asp-net-core", "ApiDemo", new UserPackageRequest("Humanizer.Core", "2.14.1"));

        var command = plan.Commands.Single(command => command.Arguments.Contains("Humanizer.Core"));
        Assert.Equal("dotnet", command.Executable);
        Assert.Equal(
            ["add", "package", "Humanizer.Core", "--version", "2.14.1", "--no-restore", "--project", "ApiDemo.csproj"],
            command.Arguments);
        Assert.False(command.RequiresNetwork);
        Assert.False(plan.RequiresNetwork);
        Assert.Contains(plan.Files, file => file.Path == "ApiDemo.csproj" && file.Purpose.Contains("Humanizer.Core", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Files, file => file.Path == "package-lock.json");
        Assert.Contains(plan.Risks, risk => risk.Message.Contains("NuGet", StringComparison.Ordinal));
    }

    [Fact]
    public void AvaloniaPlanAcceptsNuGetPackages()
    {
        var plan = Plan("avalonia", "DesktopDemo", new UserPackageRequest("CommunityToolkit.Mvvm", "8.4.0"));
        Assert.Single(plan.Packages, package => package.PackageId == "CommunityToolkit.Mvvm");
    }

    [Theory]
    [InlineData("nextjs")]
    [InlineData("fastapi")]
    [InlineData("tauri")]
    public void RecipesWithoutPackageManagerSupportRefuseCleanly(string recipeId)
    {
        var exception = Assert.Throws<ArgumentException>(() => Plan(recipeId, "Demo", new UserPackageRequest("left-pad", "1.3.0")));
        Assert.Contains("ne prend pas en charge les paquets supplémentaires", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PlanWithoutPackagesIsUnchangedAndManifestOptionsStayNull()
    {
        var plan = ProjectGenerationPlanner.CreatePlan("react", "WebDemo", Out);
        Assert.Null(plan.Options.Packages);
        Assert.DoesNotContain(plan.Risks, risk => risk.Message.Contains("Paquets choisis", StringComparison.Ordinal));
    }

    [Fact]
    public void RejectsInvalidDuplicateAndModuleConflictingPackages()
    {
        Assert.Throws<ArgumentException>(() => Plan("react", "WebDemo", new UserPackageRequest("left-pad", "latest")));
        Assert.Throws<ArgumentException>(() => Plan("react", "WebDemo", new UserPackageRequest("file:../x", "1.0.0")));
        Assert.Throws<ArgumentException>(() => Plan("react", "WebDemo",
            new UserPackageRequest("left-pad", "1.3.0"), new UserPackageRequest("left-pad", "1.3.0")));
        var conflict = Assert.Throws<ArgumentException>(() => ProjectGenerationPlanner.CreatePlan(
            RecipeCatalog.LoadEmbedded().FindById("react")!, "WebDemo", Out,
            requestedModuleIds: ["storybook"], options: With(new UserPackageRequest("storybook", "11.0.6"))));
        Assert.Contains("déjà imposé", conflict.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Plan("asp-net-core", "ApiDemo", new UserPackageRequest("Humanizer.Core", "2.14.1", true)));
    }

    [Fact]
    public void StorybookModuleIsReactOnlyPinnedAndPlansDevelopmentPackagesScriptsAndFiles()
    {
        var module = ModuleCatalog.LoadEmbedded().FindById("storybook")!;
        Assert.Equal(["react"], module.SupportedFrameworkIds);
        var packages = module.Operations.Where(operation => operation.Kind == ModuleOperationKind.AddDevPackageReference).ToArray();
        Assert.Contains(packages, operation => operation.Target == "storybook");
        Assert.Contains(packages, operation => operation.Target == "@storybook/react-vite");
        Assert.All(packages, operation => Assert.Matches(@"^\d+\.\d+\.\d+$", operation.Value));
        Assert.Contains(module.Operations, operation => operation.Kind == ModuleOperationKind.SetConfigurationValue
            && operation.Target == "scripts:build-storybook");
        Assert.All(module.Operations.Where(operation => operation.Kind == ModuleOperationKind.SetConfigurationValue),
            operation => Assert.Contains("--disable-telemetry", operation.Value, StringComparison.Ordinal));

        var plan = ProjectGenerationPlanner.CreatePlan("react", "WebDemo", Out, ["storybook"]);
        Assert.All(plan.BlockingIssues, blocker => Assert.StartsWith("tool-", blocker.Code, StringComparison.Ordinal));
        Assert.Equal(4, plan.Commands.Count(command => command.Arguments.Contains("--save-dev")));
        Assert.All(plan.Commands.Where(command => command.Arguments.Contains("--save-dev")),
            command => Assert.Contains("--ignore-scripts", command.Arguments));
        Assert.Contains(plan.Files, file => file.Path.Replace('\\', '/') == ".storybook/main.ts");
        Assert.Contains(plan.Files, file => file.Path == "package-lock.json");
        Assert.Throws<NotSupportedException>(() => ProjectGenerationPlanner.CreatePlan("nextjs", "WebDemo", Out, ["storybook"]));
    }

    [Fact]
    public void StorybookIsRejectedForDotnetRecipes()
    {
        Assert.Throws<NotSupportedException>(() => ProjectGenerationPlanner.CreatePlan("asp-net-core", "ApiDemo", Out, ["storybook"]));
    }

    [Fact]
    public void CommandBuilderRejectsDevelopmentFlagForNuGet() =>
        Assert.Throws<ArgumentException>(() => RecipePackageManagerCommandBuilder.Build(
            new AddPackageReferenceRecipeStep(RecipePackageManager.Dotnet, "Humanizer.Core", "2.14.1"), "Api", true));
}
