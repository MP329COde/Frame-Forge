using System.Text;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public void SearchQuery_UpdatesFilteredFrameworksAndEmptyState()
    {
        var viewModel = CreateViewModel();

        Assert.Equal(2, viewModel.FilteredFrameworks.Count);
        Assert.False(viewModel.HasNoSearchResults);

        viewModel.SearchQuery = "unknown";

        Assert.Empty(viewModel.FilteredFrameworks);
        Assert.True(viewModel.HasNoSearchResults);

        viewModel.SearchQuery = "react";

        Assert.Single(viewModel.FilteredFrameworks);
        Assert.False(viewModel.HasNoSearchResults);
    }

    [Fact]
    public void SelectingFramework_OpensDetailAndBackCommandReturnsToCatalog()
    {
        var viewModel = CreateViewModel();
        viewModel.SelectedFramework = viewModel.FilteredFrameworks[0];

        Assert.True(viewModel.IsDetailPage);

        viewModel.NavigateBackToCatalogCommand.Execute(null);

        Assert.True(viewModel.IsCatalogPage);
        Assert.Null(viewModel.SelectedFramework);
    }

    [Fact]
    public void MissingCatalog_ExposesErrorAndDisablesAnalysis()
    {
        var viewModel = new MainWindowViewModel(null, "Catalogue indisponible.", new FakeProjectGenerationService());

        Assert.True(viewModel.HasCatalogError);
        Assert.False(viewModel.CanAnalyze);
        Assert.False(viewModel.HasNoSearchResults);
    }

    [Fact]
    public async Task GenerationRequiresPreviewAndReviewBeforeCallingService()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var service = new FakeProjectGenerationService();
            var viewModel = CreateViewModel(service);
            viewModel.NewProjectName = "DemoApi";
            viewModel.OutputDirectory = outputDirectory;

            viewModel.PreviewProjectPlanCommand.Execute(null);

            Assert.True(viewModel.HasPlanPreview);
            Assert.False(viewModel.CanGenerateProject);
            Assert.Null(service.LastPlan);

            viewModel.IsPlanReviewed = true;
            Assert.True(viewModel.CanGenerateProject);

            await viewModel.GenerateProjectCommand.ExecuteAsync(null);

            Assert.Equal("asp-net-core", service.LastPlan?.TemplateId);
            Assert.False(service.LastAllowNetwork);
            Assert.Contains("Projet créé", viewModel.GenerationMessage, StringComparison.Ordinal);
            Assert.Equal("Génération terminée.", viewModel.GenerationOutput);
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    [Fact]
    public void NetworkTemplateRequiresSeparateExplicitPermission()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var viewModel = CreateViewModel();
            viewModel.NewProjectName = "WebDemo";
            viewModel.OutputDirectory = outputDirectory;
            viewModel.SelectedTemplate = viewModel.AvailableTemplates
                .Single(template => template.Framework.Id == "react");

            viewModel.PreviewProjectPlanCommand.Execute(null);
            viewModel.IsPlanReviewed = true;

            Assert.True(viewModel.IsNetworkTemplate);
            Assert.False(viewModel.CanGenerateProject);

            viewModel.AllowNetworkAccess = true;

            Assert.True(viewModel.CanGenerateProject);
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    [Fact]
    public void ChangingProjectInputsInvalidatesTheReviewedPlan()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var viewModel = CreateViewModel();
            viewModel.NewProjectName = "DemoApi";
            viewModel.OutputDirectory = outputDirectory;
            viewModel.PreviewProjectPlanCommand.Execute(null);
            viewModel.IsPlanReviewed = true;

            Assert.True(viewModel.CanGenerateProject);

            viewModel.NewProjectName = "ChangedApi";

            Assert.False(viewModel.HasPlanPreview);
            Assert.False(viewModel.CanGenerateProject);
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    private static MainWindowViewModel CreateViewModel(FakeProjectGenerationService? service = null) =>
        new(CreateCatalog(), null, service ?? new FakeProjectGenerationService());

    private static FrameworkCatalog CreateCatalog()
    {
        const string json = """
            [{
              "id": "asp-net-core",
              "name": "ASP.NET Core",
              "language": "C#",
              "category": "Web API",
              "description": "Framework web .NET",
              "documentationUrl": "https://learn.microsoft.com/aspnet/core/",
              "creationCommand": "dotnet new webapi",
              "supportLevel": "experimental"
            }, {
              "id": "react",
              "name": "React",
              "language": "TypeScript",
              "category": "Web",
              "description": "Bibliothèque d'interface web",
              "documentationUrl": "https://react.dev/",
              "creationCommand": "npm create vite",
              "supportLevel": "experimental"
            }]
            """;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return FrameworkCatalog.Load(stream);
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"frameforge-desktop-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class FakeProjectGenerationService : IProjectGenerationService
    {
        public ProjectGenerationPlan? LastPlan { get; private set; }

        public bool LastAllowNetwork { get; private set; }

        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan,
            bool allowNetwork,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastPlan = plan;
            LastAllowNetwork = allowNetwork;
            return Task.FromResult(new ProjectGenerationResult(plan.TargetPath, "Génération terminée.", string.Empty));
        }
    }
}
