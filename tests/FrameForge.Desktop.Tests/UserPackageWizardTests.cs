using System.Text;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class UserPackageWizardTests
{
    [Fact]
    public async Task NpmPackagesAreValidatedListedRemovedAndIncludedInThePlanPreview()
    {
        var wizard = CreateViewModel().NewProjectScreen;
        wizard.SelectedTemplate = wizard.AvailableTemplates.Single(template => template.Framework.Id == "react");
        Assert.True(wizard.SupportsExtraPackages);
        Assert.True(wizard.CanAddDevelopmentPackage);

        wizard.NewPackageName = "@storybook/react-vite";
        wizard.NewPackageVersion = "latest";
        await wizard.AddPackageCommand.ExecuteAsync(null);
        Assert.True(wizard.HasPackageError);
        Assert.Contains("exacte", wizard.PackageErrorMessage, StringComparison.Ordinal);
        Assert.Empty(wizard.ExtraPackages);

        wizard.NewPackageName = "file:../local";
        wizard.NewPackageVersion = "1.0.0";
        await wizard.AddPackageCommand.ExecuteAsync(null);
        Assert.Contains("URL", wizard.PackageErrorMessage, StringComparison.Ordinal);

        wizard.NewPackageName = "@storybook/react-vite";
        wizard.NewPackageVersion = "11.0.6";
        wizard.NewPackageIsDevelopment = true;
        await wizard.AddPackageCommand.ExecuteAsync(null);
        Assert.False(wizard.HasPackageError);
        var item = Assert.Single(wizard.ExtraPackages);
        Assert.Equal("@storybook/react-vite@11.0.6 (npm, développement)", item.Summary);
        Assert.Equal(string.Empty, wizard.NewPackageName);
        Assert.False(wizard.NewPackageIsDevelopment);

        wizard.NewPackageName = "@storybook/react-vite";
        wizard.NewPackageVersion = "11.0.6";
        await wizard.AddPackageCommand.ExecuteAsync(null);
        Assert.Contains("plusieurs fois", wizard.PackageErrorMessage, StringComparison.Ordinal);

        var output = Directory.CreateTempSubdirectory("frameforge-wizard-").FullName;
        try
        {
            wizard.NewProjectName = "WizardWeb";
            wizard.OutputDirectory = output;
            await wizard.PreviewProjectPlanCommand.ExecuteAsync(null);
            Assert.Contains("@storybook/react-vite@11.0.6", wizard.PlanPreviewText, StringComparison.Ordinal);
            Assert.Contains("--save-dev", wizard.PlanPreviewText, StringComparison.Ordinal);
            Assert.Contains("package-lock.json", wizard.PlanPreviewText, StringComparison.Ordinal);
            Assert.Contains("--ignore-scripts", wizard.PlanPreviewText, StringComparison.Ordinal);
            Assert.Contains("--dev-package '@storybook/react-vite@11.0.6'", wizard.EquivalentCliCommand, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }

        wizard.RemovePackageCommand.Execute(item);
        Assert.Empty(wizard.ExtraPackages);
        Assert.False(wizard.HasPlanPreview);
    }

    [Fact]
    public async Task NuGetPackagesHaveNoDevelopmentOptionAndRejectNpmStyleNames()
    {
        var wizard = CreateViewModel().NewProjectScreen;
        wizard.SelectedTemplate = wizard.AvailableTemplates.Single(template => template.Framework.Id == "asp-net-core");
        Assert.True(wizard.SupportsExtraPackages);
        Assert.False(wizard.CanAddDevelopmentPackage);

        wizard.NewPackageName = "@scope/name";
        wizard.NewPackageVersion = "1.0.0";
        await wizard.AddPackageCommand.ExecuteAsync(null);
        Assert.True(wizard.HasPackageError);

        wizard.NewPackageName = "Humanizer.Core";
        wizard.NewPackageVersion = "2.14.1";
        await wizard.AddPackageCommand.ExecuteAsync(null);
        Assert.Equal("Humanizer.Core@2.14.1 (NuGet)", Assert.Single(wizard.ExtraPackages).Summary);
    }

    [Fact]
    public async Task RecipesWithoutPackageSupportExplainItAndRefuseToAdd()
    {
        var wizard = CreateViewModel().NewProjectScreen;
        wizard.SelectedTemplate = wizard.AvailableTemplates.Single(template => template.Framework.Id == "fastapi");
        Assert.False(wizard.SupportsExtraPackages);
        Assert.True(wizard.DoesNotSupportExtraPackages);
        Assert.Contains("ne prend pas en charge", wizard.ExtraPackagesDescription, StringComparison.Ordinal);

        wizard.NewPackageName = "left-pad";
        wizard.NewPackageVersion = "1.3.0";
        Assert.False(wizard.AddPackageCommand.CanExecute(null));
    }

    [Fact]
    public async Task LatestStableVersionIsResolvedOnExplicitRequestAndFailuresAreShownInFrench()
    {
        var wizard = CreateViewModel().NewProjectScreen;
        wizard.SelectedTemplate = wizard.AvailableTemplates.Single(template => template.Framework.Id == "react");
        var requests = new List<(PackageEcosystem, string)>();
        wizard.PackageVersionResolver = (ecosystem, id, _) =>
        {
            requests.Add((ecosystem, id));
            return Task.FromResult("1.3.0");
        };

        wizard.NewPackageName = "left-pad";
        await wizard.ResolvePackageVersionCommand.ExecuteAsync(null);
        Assert.Equal("1.3.0", wizard.NewPackageVersion);
        Assert.Equal([(PackageEcosystem.Npm, "left-pad")], requests);

        wizard.PackageVersionResolver = (_, _, _) => throw new InvalidOperationException("Le registre officiel n'a pas confirmé les versions.");
        await wizard.ResolvePackageVersionCommand.ExecuteAsync(null);
        Assert.Contains("registre officiel", wizard.PackageErrorMessage, StringComparison.Ordinal);

        wizard.NewPackageName = "file:x";
        await wizard.ResolvePackageVersionCommand.ExecuteAsync(null);
        Assert.Single(requests);
        Assert.Contains("URL", wizard.PackageErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangingFrameworkClearsAddedPackages()
    {
        var wizard = CreateViewModel().NewProjectScreen;
        wizard.SelectedTemplate = wizard.AvailableTemplates.Single(template => template.Framework.Id == "react");
        wizard.NewPackageName = "left-pad";
        wizard.NewPackageVersion = "1.3.0";
        await wizard.AddPackageCommand.ExecuteAsync(null);
        Assert.True(wizard.HasExtraPackages);

        wizard.SelectedTemplate = wizard.AvailableTemplates.Single(template => template.Framework.Id == "asp-net-core");
        Assert.False(wizard.HasExtraPackages);
    }

    private static MainWindowViewModel CreateViewModel()
    {
        const string json = """
            [
              {"id":"asp-net-core","name":"ASP.NET Core","language":"C#","category":"Web API","description":"Framework web .NET","documentationUrl":"https://learn.microsoft.com/aspnet/core/","creationCommand":"dotnet new webapi","supportLevel":"experimental"},
              {"id":"react","name":"React","language":"TypeScript","category":"Web","description":"Interface web","documentationUrl":"https://react.dev/","creationCommand":"npm create vite","supportLevel":"experimental"},
              {"id":"fastapi","name":"FastAPI","language":"Python","category":"Web API","description":"API Python","documentationUrl":"https://fastapi.tiangolo.com/","creationCommand":"uv init","supportLevel":"experimental"}
            ]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new NoopGenerationService(),
            containerServiceLifecycle: new UiTestApplication.IsolatedServices());
    }

    private sealed class NoopGenerationService : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan, bool allowNetwork, CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null) =>
            Task.FromResult(new ProjectGenerationResult(plan.TargetPath, string.Empty, string.Empty));
    }
}
