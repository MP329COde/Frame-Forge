using System.Text;
using FrameForge.Core;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Tests;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public void SearchQuery_UpdatesFilteredFrameworksAndEmptyState()
    {
        var viewModel = new MainWindowViewModel(CreateCatalog(), null);

        Assert.Single(viewModel.FilteredFrameworks);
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
        var viewModel = new MainWindowViewModel(CreateCatalog(), null);
        viewModel.SelectedFramework = viewModel.FilteredFrameworks[0];

        Assert.True(viewModel.IsDetailPage);

        viewModel.NavigateBackToCatalogCommand.Execute(null);

        Assert.True(viewModel.IsCatalogPage);
        Assert.Null(viewModel.SelectedFramework);
    }

    [Fact]
    public void MissingCatalog_ExposesErrorAndDisablesAnalysis()
    {
        var viewModel = new MainWindowViewModel(null, "Catalogue indisponible.");

        Assert.True(viewModel.HasCatalogError);
        Assert.False(viewModel.CanAnalyze);
        Assert.False(viewModel.HasNoSearchResults);
    }

    private static FrameworkCatalog CreateCatalog()
    {
        const string json = """
            [{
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
}
