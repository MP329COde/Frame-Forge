using System.Text;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;
using Microsoft.Data.Sqlite;

namespace FrameForge.Desktop.Tests;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public void PaletteSearchFiltersIndependentlyAndResetsWhenReopened()
    {
        var viewModel = CreateViewModel();
        viewModel.SearchQuery = "asp";
        viewModel.OpenPaletteCommand.Execute(null);

        viewModel.PaletteQuery = "  REACT  ";

        Assert.Equal(2, viewModel.FilteredPaletteEntries.Count);
        Assert.All(viewModel.FilteredPaletteEntries, entry => Assert.Contains("React", entry.Label));
        Assert.Equal("asp", viewModel.SearchQuery);
        Assert.Equal(viewModel.FilteredPaletteEntries[0], viewModel.SelectedPaletteEntry);

        viewModel.PaletteQuery = "theme contraste eleve";
        Assert.Contains("Contraste élevé", Assert.Single(viewModel.FilteredPaletteEntries).Label);
        viewModel.PaletteQuery = "no such command";
        Assert.Empty(viewModel.FilteredPaletteEntries);
        Assert.True(viewModel.HasNoPaletteResults);
        Assert.Null(viewModel.SelectedPaletteEntry);

        viewModel.ClosePaletteCommand.Execute(null);
        viewModel.OpenPaletteCommand.Execute(null);
        Assert.True(viewModel.IsPaletteOpen);
        Assert.Empty(viewModel.PaletteQuery);
        Assert.False(viewModel.HasNoPaletteResults);
    }

    [Fact]
    public void ResponsiveSidebarSizingPreservesManualToggle()
    {
        var viewModel = CreateViewModel();
        viewModel.ApplyResponsiveSidebarState(isExpanded: true);
        Assert.True(viewModel.IsSidebarExpanded);

        viewModel.ToggleSidebarCommand.Execute(null);
        Assert.False(viewModel.IsSidebarExpanded);

        viewModel.ApplyResponsiveSidebarState(isExpanded: true);
        viewModel.ApplyResponsiveSidebarState(isExpanded: false);

        Assert.False(viewModel.IsSidebarExpanded);
    }

    [Fact]
    public void ScreenViewModelsShareTheApplicationShellWithoutSharingScreenIdentity()
    {
        var viewModel = CreateViewModel();
        var screens = new ScreenViewModel[]
        {
            viewModel.HomeScreen,
            viewModel.ProjectsScreen,
            viewModel.DescriptionScreen,
            viewModel.CatalogScreen,
            viewModel.FrameworkDetailScreen,
            viewModel.CompareScreen,
            viewModel.NewProjectScreen
        };

        Assert.All(screens, screen => Assert.Same(viewModel, screen.Shell));
        Assert.Equal(screens.Length, screens.Distinct().Count());
        Assert.True(viewModel.HomeScreen.IsActive);

        viewModel.NavigateToProjectsCommand.Execute(null);

        Assert.False(viewModel.HomeScreen.IsActive);
        Assert.True(viewModel.ProjectsScreen.IsActive);
    }

    [Theory]
    [InlineData("Accueil")]
    [InlineData("Projets")]
    [InlineData("Décrire un projet")]
    [InlineData("Catalogue")]
    [InlineData("Comparer")]
    [InlineData("Nouveau projet")]
    public void PaletteExecutesNavigationAndCloses(string page)
    {
        var viewModel = CreateViewModel();
        viewModel.OpenPaletteCommand.Execute(null);
        var entry = viewModel.FilteredPaletteEntries.Single(item => item.Label == $"Ouvrir : {page}");

        viewModel.ExecutePaletteEntryCommand.Execute(entry);

        Assert.Equal(page, viewModel.CurrentPage);
        Assert.False(viewModel.IsPaletteOpen);
    }

    [Fact]
    public void PaletteExecutesThemeFrameworkAndProjectCommands()
    {
        var viewModel = CreateViewModel();
        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.ExecutePaletteEntryCommand.Execute(
            viewModel.FilteredPaletteEntries.Single(item => item.Label == "Thème : Clair"));
        Assert.Equal("Clair", viewModel.SelectedTheme);
        Assert.False(viewModel.IsPaletteOpen);

        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.ExecutePaletteEntryCommand.Execute(
            viewModel.FilteredPaletteEntries.Single(item => item.Label == "Détail : React"));
        Assert.True(viewModel.IsDetailPage);
        Assert.Equal("react", viewModel.SelectedFramework?.Framework.Id);
        Assert.False(viewModel.IsPaletteOpen);

        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.ExecutePaletteEntryCommand.Execute(
            viewModel.FilteredPaletteEntries.Single(item => item.Label == "Créer : React"));
        Assert.True(viewModel.IsNewProjectPage);
        Assert.Equal("react", viewModel.SelectedTemplate?.Framework.Id);
        Assert.False(viewModel.IsPaletteOpen);
        viewModel.NavigateBackCommand.Execute(null);
        Assert.True(viewModel.IsDetailPage);
    }

    [Fact]
    public void PaletteOffersReferenceDetailsButNotUnsupportedProjectCreation()
    {
        const string json = """
            [{
              "id": "reference",
              "name": "Reference Framework",
              "language": "C#",
              "category": "Web",
              "description": "Reference only",
              "documentationUrl": "https://example.com/",
              "creationCommand": "example",
              "supportLevel": "reference"
            }]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var viewModel = new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService());
        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.PaletteQuery = "reference";

        var entry = Assert.Single(viewModel.FilteredPaletteEntries);
        Assert.Equal("Détail : Reference Framework", entry.Label);
        viewModel.ExecutePaletteEntryCommand.Execute(entry);
        Assert.True(viewModel.IsDetailPage);
        Assert.False(viewModel.IsPaletteOpen);
    }

    [Fact]
    public void PaletteWithMissingCatalogStillOffersPagesAndThemesAndRejectsStaleEntries()
    {
        var viewModel = new MainWindowViewModel(null, "unavailable", new FakeProjectGenerationService());
        viewModel.OpenPaletteCommand.Execute(null);
        var entry = viewModel.FilteredPaletteEntries.Single(item => item.Label == "Ouvrir : Catalogue");
        Assert.DoesNotContain(viewModel.FilteredPaletteEntries, item => item.Kind is "Framework" or "Projet");
        viewModel.PaletteQuery = "nothing";
        viewModel.ExecutePaletteEntryCommand.Execute(entry);
        Assert.True(viewModel.IsPaletteOpen);
        Assert.True(viewModel.IsHomePage);
        viewModel.ClosePaletteCommand.Execute(null);
        Assert.False(viewModel.IsPaletteOpen);
    }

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
    public void CategoryLanguageAndSearchFiltersCanBeCombined()
    {
        var viewModel = CreateViewModel();

        viewModel.SelectedCategory = "Web";

        Assert.Equal("React", Assert.Single(viewModel.FilteredFrameworks).Framework.Name);

        viewModel.SelectedLanguage = "C#";

        Assert.Empty(viewModel.FilteredFrameworks);
        Assert.True(viewModel.HasNoSearchResults);

        viewModel.SelectedCategory = "Toutes";
        viewModel.SearchQuery = "asp-net-core";

        Assert.Equal("ASP.NET Core", Assert.Single(viewModel.FilteredFrameworks).Framework.Name);
        Assert.False(viewModel.HasNoSearchResults);
    }

    [Fact]
    public async Task FavoritesCanBeMarkedAndUsedAsAFilter()
    {
        var viewModel = CreateViewModel();
        var react = viewModel.FilteredFrameworks.Single(framework => framework.Framework.Id == "react");

        await viewModel.ToggleFavoriteCommand.ExecuteAsync(react);

        Assert.Equal(1, viewModel.FavoriteCount);
        Assert.Contains(viewModel.FilteredFrameworks, framework =>
            framework.Framework.Id == "react" && framework.IsFavorite);

        viewModel.ToggleFavoritesOnlyCommand.Execute(null);

        Assert.True(viewModel.ShowFavoritesOnly);
        Assert.Equal("react", Assert.Single(viewModel.FilteredFrameworks).Framework.Id);

        viewModel.SelectedCategory = "Web API";

        Assert.Empty(viewModel.FilteredFrameworks);
        Assert.True(viewModel.HasNoSearchResults);
    }

    [Fact]
    public async Task SortingIsStableAndComposesWithFiltersAndFavorites()
    {
        const string json = """
            [
              {"id":"zulu","name":"Zulu","language":"C#","category":"Web","description":"web","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"alpha-first","name":"Alpha","language":"C#","category":"Web","description":"web","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"alpha-second","name":"alpha","language":"C#","category":"Web","description":"web","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"},
              {"id":"other","name":"Beta","language":"Python","category":"Data","description":"data","documentationUrl":"https://example.com/","creationCommand":"example","supportLevel":"reference"}
            ]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var viewModel = new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService());

        viewModel.SelectedCatalogSort = "Nom : A à Z";
        Assert.Equal(["alpha-first", "alpha-second", "other", "zulu"],
            viewModel.FilteredFrameworks.Select(card => card.Framework.Id));

        viewModel.SelectedCatalogSort = "Nom : Z à A";
        Assert.Equal(["zulu", "other", "alpha-first", "alpha-second"],
            viewModel.FilteredFrameworks.Select(card => card.Framework.Id));

        await viewModel.ToggleFavoriteCommand.ExecuteAsync(viewModel.FilteredFrameworks.Single(card => card.Framework.Id == "zulu"));
        await viewModel.ToggleFavoriteCommand.ExecuteAsync(viewModel.FilteredFrameworks.Single(card => card.Framework.Id == "alpha-first"));
        viewModel.SearchQuery = "web";
        viewModel.SelectedCategory = "Web";
        viewModel.SelectedLanguage = "C#";
        viewModel.ShowFavoritesOnly = true;
        Assert.Equal(["zulu", "alpha-first"], viewModel.FilteredFrameworks.Select(card => card.Framework.Id));

        viewModel.SelectedCatalogSort = "Nom : A à Z";
        Assert.Equal(["alpha-first", "zulu"], viewModel.FilteredFrameworks.Select(card => card.Framework.Id));
        viewModel.SelectedLanguage = "Python";
        Assert.True(viewModel.HasNoSearchResults);
        viewModel.ResetCatalogFiltersCommand.Execute(null);
        Assert.Equal("Nom : A à Z", viewModel.SelectedCatalogSort);
        Assert.Equal(["alpha-first", "alpha-second", "other", "zulu"],
            viewModel.FilteredFrameworks.Select(card => card.Framework.Id));

        viewModel.SelectedCatalogSort = "Ordre du catalogue";
        Assert.Equal(["zulu", "alpha-first", "alpha-second", "other"],
            viewModel.FilteredFrameworks.Select(card => card.Framework.Id));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(12, 1, 12)]
    [InlineData(24, 2, 12)]
    [InlineData(25, 3, 1)]
    public void CatalogPaginationRespectsBoundariesAndCounts(int count, int pages, int lastPageSize)
    {
        var viewModel = CreatePaginatedViewModel(count);

        Assert.Equal(count, viewModel.CatalogResultCount);
        Assert.Equal(count, viewModel.FilteredFrameworks.Count);
        Assert.Equal(pages, viewModel.CatalogPageCount);
        Assert.Equal(Math.Min(12, count), viewModel.PagedFrameworks.Count);
        var seenIds = viewModel.PagedFrameworks.Select(card => card.Framework.Id).ToList();
        Assert.False(viewModel.PreviousCatalogPageCommand.CanExecute(null));
        viewModel.PreviousCatalogPageCommand.Execute(null);
        Assert.Equal(1, viewModel.CatalogPageNumber);

        while (viewModel.NextCatalogPageCommand.CanExecute(null))
        {
            viewModel.NextCatalogPageCommand.Execute(null);
            seenIds.AddRange(viewModel.PagedFrameworks.Select(card => card.Framework.Id));
        }

        Assert.Equal(viewModel.FilteredFrameworks.Select(card => card.Framework.Id), seenIds);
        Assert.Equal(Math.Max(1, pages), viewModel.CatalogPageNumber);
        Assert.Equal(lastPageSize, viewModel.PagedFrameworks.Count);
        Assert.False(viewModel.HasNoSearchResults);
        Assert.False(viewModel.NextCatalogPageCommand.CanExecute(null));
        viewModel.NextCatalogPageCommand.Execute(null);
        Assert.Equal(Math.Max(1, pages), viewModel.CatalogPageNumber);
        if (pages > 1)
        {
            viewModel.PreviousCatalogPageCommand.Execute(null);
            Assert.Equal(pages - 1, viewModel.CatalogPageNumber);
            Assert.Equal(12, viewModel.PagedFrameworks.Count);
        }
    }

    [Theory]
    [InlineData("search")]
    [InlineData("category")]
    [InlineData("language")]
    [InlineData("favorites")]
    [InlineData("sort")]
    public void ChangingCatalogCriteriaResetsLaterPage(string criterion)
    {
        var viewModel = CreatePaginatedViewModel(25);
        viewModel.NextCatalogPageCommand.Execute(null);
        viewModel.NextCatalogPageCommand.Execute(null);

        switch (criterion)
        {
            case "search": viewModel.SearchQuery = "Framework 00"; break;
            case "category": viewModel.SelectedCategory = "Web"; break;
            case "language": viewModel.SelectedLanguage = "C#"; break;
            case "favorites": viewModel.ShowFavoritesOnly = true; break;
            case "sort": viewModel.SelectedCatalogSort = "Nom : Z à A"; break;
        }

        Assert.Equal(1, viewModel.CatalogPageNumber);
        Assert.Equal(Math.Min(12, viewModel.CatalogResultCount), viewModel.PagedFrameworks.Count);
        Assert.False(viewModel.PreviousCatalogPageCommand.CanExecute(null));
        Assert.Equal(viewModel.CatalogResultCount == 0, viewModel.HasNoSearchResults);
        Assert.Contains($"{viewModel.CatalogResultCount} résultat", viewModel.CatalogPageStatus);
    }

    [Fact]
    public async Task RemovingFavoriteClampsPageAndPreservesLayoutAndNavigation()
    {
        var viewModel = CreatePaginatedViewModel(25, 13);
        viewModel.ShowFavoritesOnly = true;
        viewModel.ShowCatalogListCommand.Execute(null);
        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.NextCatalogPageCommand.Execute(null);
        var lastFavorite = Assert.Single(viewModel.PagedFrameworks);
        viewModel.OpenFrameworkDetailsCommand.Execute(lastFavorite);
        viewModel.NavigateBackCommand.Execute(null);
        Assert.True(viewModel.IsCatalogPage);
        Assert.Equal(2, viewModel.CatalogPageNumber);
        Assert.False(viewModel.IsCatalogGridView);

        await viewModel.ToggleFavoriteCommand.ExecuteAsync(lastFavorite);

        Assert.Equal(12, viewModel.CatalogResultCount);
        Assert.Equal(1, viewModel.CatalogPageCount);
        Assert.Equal(1, viewModel.CatalogPageNumber);
        Assert.Equal(12, viewModel.PagedFrameworks.Count);
        Assert.False(viewModel.HasNoSearchResults);
        Assert.False(viewModel.IsCatalogGridView);
    }

    [Fact]
    public void CatalogViewSelectionUpdatesLayoutAndPreservesResults()
    {
        var viewModel = CreateViewModel();
        viewModel.SearchQuery = "react";
        var notifications = new List<string?>();
        viewModel.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        Assert.True(viewModel.IsCatalogGridView);
        viewModel.ShowCatalogListCommand.Execute(null);
        Assert.False(viewModel.IsCatalogGridView);
        Assert.True(viewModel.IsCatalogListView);
        Assert.Equal(1, viewModel.CatalogColumns);
        Assert.Equal(0, viewModel.CatalogCardMinHeight);
        Assert.Contains(nameof(viewModel.CatalogColumns), notifications);
        Assert.Contains(nameof(viewModel.IsCatalogListView), notifications);
        Assert.Equal("react", Assert.Single(viewModel.FilteredFrameworks).Framework.Id);

        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.OpenFrameworkDetailsCommand.Execute(viewModel.FilteredFrameworks[0]);
        viewModel.NavigateBackToCatalogCommand.Execute(null);
        Assert.True(viewModel.IsCatalogListView);
        viewModel.ShowCatalogGridCommand.Execute(null);
        Assert.True(viewModel.IsCatalogGridView);
        Assert.False(viewModel.IsCatalogListView);
        Assert.Equal(3, viewModel.CatalogColumns);
        Assert.Equal("react", Assert.Single(viewModel.FilteredFrameworks).Framework.Id);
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
    public void NavigationHistoryRestoresCatalogAndDetailPages()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.SelectedFramework = viewModel.FilteredFrameworks
            .Single(framework => framework.Framework.Id == "react");

        Assert.True(viewModel.IsDetailPage);
        Assert.True(viewModel.CanNavigateBack);
        Assert.False(viewModel.CanNavigateForward);

        viewModel.NavigateBackCommand.Execute(null);

        Assert.True(viewModel.IsCatalogPage);
        Assert.Null(viewModel.SelectedFramework);
        Assert.True(viewModel.CanNavigateForward);

        viewModel.NavigateForwardCommand.Execute(null);

        Assert.True(viewModel.IsDetailPage);
        Assert.Equal("react", viewModel.SelectedFramework?.Framework.Id);
        Assert.True(viewModel.CanNavigateBack);
        Assert.False(viewModel.CanNavigateForward);
    }

    [Fact]
    public void FrameworkCardsCanOpenDetailsAndBeCompared()
    {
        var viewModel = CreateViewModel();
        viewModel.NavigateToCatalogCommand.Execute(null);
        var react = viewModel.FilteredFrameworks.Single(framework => framework.Framework.Id == "react");

        viewModel.CompareScreen.ToggleComparisonCommand.Execute(react);
        Assert.Equal(1, viewModel.CompareScreen.CompareCount);
        Assert.Equal("react", Assert.Single(viewModel.CompareScreen.ComparedFrameworks).Framework.Id);

        viewModel.NavigateToCompareCommand.Execute(null);
        Assert.True(viewModel.IsComparePage);

        viewModel.CompareScreen.ToggleComparisonCommand.Execute(react);
        Assert.True(viewModel.CompareScreen.HasNoComparisons);
        Assert.Empty(viewModel.CompareScreen.ComparedFrameworks);

        viewModel.NavigateToCatalogCommand.Execute(null);
        viewModel.OpenFrameworkDetailsCommand.Execute(react);
        Assert.True(viewModel.IsDetailPage);
        Assert.Equal("React", viewModel.FrameworkDetailScreen.SelectedFrameworkName);
    }

    [Fact]
    public async Task SelectThemeCommandOnlyAcceptsAvailableThemes()
    {
        var viewModel = CreateViewModel();

        await viewModel.SelectThemeCommand.ExecuteAsync("Clair");

        Assert.Equal("Clair", viewModel.SelectedTheme);

        await viewModel.SelectThemeCommand.ExecuteAsync("Inconnu");

        Assert.Equal("Clair", viewModel.SelectedTheme);
    }

    [Fact]
    public async Task ThemeAndFavoritesLoadAndPersistLocally()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            await store.SaveAsync(new LocalPreferences("Clair", ["react"]));
            var preferences = await store.LoadAsync();
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                store,
                preferences);

            Assert.True(viewModel.IsLightThemeSelected);
            Assert.True(viewModel.FilteredFrameworks.Single(framework =>
                framework.Framework.Id == "react").IsFavorite);
            Assert.Equal(1, viewModel.FavoriteCount);

            await viewModel.SelectThemeCommand.ExecuteAsync("Contraste élevé");
            var react = viewModel.FilteredFrameworks.Single(framework => framework.Framework.Id == "react");
            await viewModel.ToggleFavoriteCommand.ExecuteAsync(react);

            var saved = await store.LoadAsync();
            Assert.Equal("Contraste élevé", saved.Theme);
            Assert.Empty(saved.FavoriteFrameworkIds);
            Assert.Null(viewModel.PreferencesError);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task PreferencesWriteFailureIsExposedToTheUser()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var parentFile = Path.Combine(directory, "not-a-directory");
            await File.WriteAllTextAsync(parentFile, "file");
            var store = new LocalPreferencesStore(Path.Combine(parentFile, "preferences.json"));
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                new FakeProjectGenerationService(),
                store,
                new LocalPreferences("Sombre", Array.Empty<string>()));

            await viewModel.SelectThemeCommand.ExecuteAsync("Clair");

            Assert.True(viewModel.HasPreferencesError);
            Assert.Contains("Impossible d’enregistrer", viewModel.PreferencesError, StringComparison.Ordinal);
            Assert.Equal("Clair", viewModel.SelectedTheme);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DescriptionRecommendationsCanStartProjectWithSelectedFramework()
    {
        var viewModel = CreateViewModel();
        viewModel.DescriptionScreen.ProjectDescription = "Une API ASP.NET avec une interface React";

        viewModel.DescriptionScreen.AnalyzeDescriptionCommand.Execute(null);

        Assert.Equal(
            ["asp-net-core", "react"],
            viewModel.DescriptionScreen.DescriptionRecommendations.Select(item => item.Framework.Id));
        Assert.Contains("Type de projet détecté : API.", viewModel.DescriptionScreen.AnalysisMessage);
        Assert.True(viewModel.DescriptionScreen.HasDescriptionRecommendations);

        viewModel.UseFrameworkForProjectCommand.Execute("react");

        Assert.True(viewModel.IsNewProjectPage);
        Assert.Equal("react", viewModel.SelectedTemplate?.Framework.Id);
    }

    [Fact]
    public void MissingCatalog_ExposesErrorAndDisablesAnalysis()
    {
        var viewModel = new MainWindowViewModel(null, "Catalogue indisponible.", new FakeProjectGenerationService());

        Assert.True(viewModel.HasCatalogError);
        Assert.False(viewModel.DescriptionScreen.CanAnalyze);
        Assert.False(viewModel.HasNoSearchResults);
    }

    [Fact]
    public async Task GenerationRequiresPreviewAndReviewBeforeCallingService()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var service = new FakeProjectGenerationService();
            var store = new LocalPreferencesStore(Path.Combine(outputDirectory, "preferences.json"));
            var historyPath = Path.Combine(outputDirectory, "history.db");
            var viewModel = new MainWindowViewModel(
                CreateCatalog(),
                null,
                service,
                store,
                await store.LoadAsync(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            viewModel.NewProjectName = "DemoApi";
            viewModel.OutputDirectory = outputDirectory;

            await viewModel.PreviewProjectPlanCommand.ExecuteAsync(null);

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
            var recentProject = Assert.Single(viewModel.ProjectsScreen.RecentProjects);
            Assert.Equal("DemoApi", recentProject.ProjectName);
            Assert.Equal("asp-net-core", recentProject.TemplateId);
            Assert.Equal(Path.Combine(outputDirectory, "DemoApi"), recentProject.ProjectPath);
            Assert.Equal(recentProject, Assert.Single(await new LocalProjectHistoryStore(historyPath).LoadAsync([])));
            Assert.Empty((await store.LoadAsync()).RecentProjects);
            Assert.False(File.Exists(Path.Combine(outputDirectory, "preferences.json")));

            var reopened = new MainWindowViewModel(
                CreateCatalog(), null, service,
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await reopened.ProjectsScreen.LoadProjectHistoryAsync();
            Assert.Equal(recentProject, Assert.Single(reopened.ProjectsScreen.RecentProjects));
            Assert.True(reopened.ProjectsScreen.HasRecentProjects);

            viewModel.ProjectsScreen.UseRecentProjectSetupCommand.Execute(recentProject);

            Assert.True(viewModel.IsNewProjectPage);
            Assert.Equal("DemoApi", viewModel.NewProjectName);
            Assert.Equal(outputDirectory, viewModel.OutputDirectory);
            Assert.Equal("asp-net-core", viewModel.SelectedTemplate?.Framework.Id);
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task GenerationStreamsOutputToTheLiveLog()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var service = new FakeProjectGenerationService { ReportOutput = true };
            var viewModel = CreateViewModel(service);
            viewModel.NewProjectName = "DemoApi";
            viewModel.OutputDirectory = outputDirectory;
            await viewModel.PreviewProjectPlanCommand.ExecuteAsync(null);
            viewModel.IsPlanReviewed = true;

            var logUpdated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            viewModel.GenerationLog.CollectionChanged += (_, _) =>
            {
                if (viewModel.GenerationLog.Count >= 2)
                {
                    logUpdated.TrySetResult();
                }
            };

            await viewModel.GenerateProjectCommand.ExecuteAsync(null);
            await logUpdated.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(viewModel.HasGenerationLog);
            Assert.Contains("OUT · Sortie en cours", viewModel.GenerationLog);
            Assert.Contains("ERR · Avertissement de test", viewModel.GenerationLog);
        }
        finally
        {
            Directory.Delete(outputDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task ProjectsViewFiltersRealHistoryAndKeepsSelectionAndActionsTruthful()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var history = new LocalProjectHistoryStore(historyPath);
            await history.LoadAsync([]);
            var api = new RecentProject("DemoApi", "asp-net-core",
                Path.Combine(directory, "backend", "DemoApi"), DateTimeOffset.UtcNow);
            var web = new RecentProject("WebUi", "react",
                Path.Combine(directory, "frontend", "WebUi"), DateTimeOffset.UtcNow.AddMinutes(1));
            var unknown = new RecentProject("Archived", "removed-template",
                Path.Combine(directory, "Archived"), DateTimeOffset.UtcNow.AddMinutes(2));
            foreach (var project in new[] { api, web, unknown })
            {
                await history.RecordAsync(project);
            }

            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            viewModel.NavigateToProjectsCommand.Execute(null);

            Assert.True(viewModel.IsProjectsPage);
            Assert.Equal("GÉRER", viewModel.CurrentPageSection);
            Assert.Equal([unknown, web, api], viewModel.ProjectsScreen.FilteredProjects);
            Assert.Equal(unknown, viewModel.ProjectsScreen.SelectedProject);
            Assert.False(viewModel.ProjectsScreen.ReuseSelectedProjectCommand.CanExecute(null));

            viewModel.ProjectsScreen.ProjectSearchQuery = "  FRONTEND  ";
            Assert.Equal(web, Assert.Single(viewModel.ProjectsScreen.FilteredProjects));
            Assert.Equal(web, viewModel.ProjectsScreen.SelectedProject);
            Assert.True(viewModel.ProjectsScreen.ReuseSelectedProjectCommand.CanExecute(null));
            Assert.Equal(3, viewModel.ProjectsScreen.RecentProjects.Count);

            viewModel.ProjectsScreen.ProjectSearchQuery = string.Empty;
            Assert.Equal(web, viewModel.ProjectsScreen.SelectedProject);
            viewModel.ProjectsScreen.SelectedProjectTemplateFilter = "asp-net-core";
            Assert.Equal(api, Assert.Single(viewModel.ProjectsScreen.FilteredProjects));
            Assert.Equal(api, viewModel.ProjectsScreen.SelectedProject);

            viewModel.ProjectsScreen.ProjectSearchQuery = "no matching project";
            Assert.True(viewModel.ProjectsScreen.HasNoProjectResults);
            Assert.False(viewModel.ProjectsScreen.HasSelectedProject);
            Assert.False(viewModel.ProjectsScreen.ReuseSelectedProjectCommand.CanExecute(null));

            viewModel.ProjectsScreen.ProjectSearchQuery = "demoapi";
            viewModel.ProjectsScreen.ReuseSelectedProjectCommand.Execute(null);
            Assert.True(viewModel.IsNewProjectPage);
            Assert.Equal(api.ProjectName, viewModel.NewProjectName);
            Assert.Equal(Path.GetDirectoryName(api.ProjectPath), viewModel.OutputDirectory);
            viewModel.NavigateBackCommand.Execute(null);
            Assert.True(viewModel.IsProjectsPage);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ProjectsRefreshReadsSqliteWithoutReimportingStaleJson()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var legacy = new RecentProject("Legacy", "asp-net-core",
                Path.Combine(directory, "Legacy"), DateTimeOffset.UtcNow);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferences: new LocalPreferences("Sombre", [], [legacy]),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            var added = legacy with
            {
                ProjectName = "Added",
                ProjectPath = Path.Combine(directory, "Added"),
                GeneratedAt = legacy.GeneratedAt.AddMinutes(1)
            };
            await new LocalProjectHistoryStore(historyPath).RecordAsync(added);

            await viewModel.ProjectsScreen.RefreshProjectHistoryCommand.ExecuteAsync(null);

            Assert.Equal([added, legacy], viewModel.ProjectsScreen.RecentProjects);
            Assert.Equal([added, legacy], viewModel.ProjectsScreen.FilteredProjects);
            Assert.Null(viewModel.ProjectsScreen.ProjectHistoryError);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task RemovingProjectFromProjectsViewOnlyRemovesHistoryEntry()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var older = new RecentProject("Older", "asp-net-core",
                Path.Combine(directory, "Older"), DateTimeOffset.UtcNow.AddMinutes(-1));
            var newer = new RecentProject("Newer", "react",
                Path.Combine(directory, "Newer"), DateTimeOffset.UtcNow);
            Directory.CreateDirectory(older.ProjectPath);
            Directory.CreateDirectory(newer.ProjectPath);
            var history = new LocalProjectHistoryStore(historyPath);
            await history.LoadAsync([]);
            await history.RecordAsync(older);
            await history.RecordAsync(newer);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            Assert.Equal(newer, viewModel.ProjectsScreen.SelectedProject);

            await viewModel.ProjectsScreen.RemoveSelectedProjectCommand.ExecuteAsync(null);

            Assert.Equal(older, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            Assert.Equal(older, Assert.Single(viewModel.ProjectsScreen.FilteredProjects));
            Assert.Equal(older, viewModel.ProjectsScreen.SelectedProject);
            Assert.True(Directory.Exists(older.ProjectPath));
            Assert.True(Directory.Exists(newer.ProjectPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task HistoryReadFailureIsVisibleAndThemeWritesPreserveUnmigratedJson()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var preferencesPath = Path.Combine(directory, "preferences.json");
            var preferencesStore = new LocalPreferencesStore(preferencesPath);
            var legacy = new RecentProject("Legacy", "react",
                Path.Combine(directory, "Legacy"), DateTimeOffset.UtcNow);
            await preferencesStore.SaveAsync(new LocalPreferences("Sombre", ["react"], [legacy]));
            var historyPath = Path.Combine(directory, "history.db");
            const string corruptData = "Invalid SQLite data";
            await File.WriteAllTextAsync(historyPath, corruptData);
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferencesStore, await preferencesStore.LoadAsync(),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            await viewModel.SelectThemeCommand.ExecuteAsync("Clair");

            Assert.True(viewModel.ProjectsScreen.HasProjectHistoryError);
            Assert.Contains("Impossible de lire ou migrer", viewModel.ProjectsScreen.ProjectHistoryError, StringComparison.Ordinal);
            Assert.Empty(viewModel.ProjectsScreen.RecentProjects);
            Assert.False(viewModel.ProjectsScreen.HasNoProjectResults);
            Assert.Equal(legacy, Assert.Single((await preferencesStore.LoadAsync()).RecentProjects));
            Assert.Equal(corruptData, await File.ReadAllTextAsync(historyPath));

            File.Delete(historyPath);
            await viewModel.ProjectsScreen.RefreshProjectHistoryCommand.ExecuteAsync(null);
            Assert.False(viewModel.ProjectsScreen.HasProjectHistoryError);
            Assert.Equal(legacy, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            await viewModel.SelectThemeCommand.ExecuteAsync("Sombre");
            Assert.Empty((await preferencesStore.LoadAsync()).RecentProjects);
            Assert.DoesNotContain("recentProjects", await File.ReadAllTextAsync(preferencesPath), StringComparison.Ordinal);
            Assert.Equal("react", Assert.Single((await preferencesStore.LoadAsync()).FavoriteFrameworkIds));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task HistoryMigrationFailureIsVisibleAndDoesNotDiscardLegacyProjects()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var legacy = new RecentProject("Invalid", "react", "relative/path", DateTimeOffset.UtcNow);
            var historyPath = Path.Combine(directory, "history.db");
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferences: new LocalPreferences("Sombre", [], [legacy]),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));

            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();

            Assert.True(viewModel.ProjectsScreen.HasProjectHistoryError);
            Assert.Contains("migrer", viewModel.ProjectsScreen.ProjectHistoryError, StringComparison.Ordinal);
            await Assert.ThrowsAsync<ProjectHistoryException>(() =>
                new LocalProjectHistoryStore(historyPath).RecordAsync(legacy with { ProjectPath = directory }));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task HistoryWriteFailurePreservesExistingListAndReportsGenerationAsSuccessful()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var historyPath = Path.Combine(directory, "history.db");
            var legacy = new RecentProject("Legacy", "react",
                Path.Combine(directory, "Legacy"), DateTimeOffset.UtcNow.AddMinutes(-1));
            var viewModel = new MainWindowViewModel(
                CreateCatalog(), null, new FakeProjectGenerationService(),
                preferences: new LocalPreferences("Sombre", [], [legacy]),
                projectHistoryStore: new LocalProjectHistoryStore(historyPath));
            await viewModel.ProjectsScreen.LoadProjectHistoryAsync();
            viewModel.NewProjectName = "DemoApi";
            viewModel.OutputDirectory = directory;
            await viewModel.PreviewProjectPlanCommand.ExecuteAsync(null);
            viewModel.IsPlanReviewed = true;
            using (var blocker = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = historyPath,
                Pooling = false
            }.ToString()))
            {
                blocker.Open();
                using var transaction = blocker.BeginTransaction();

                await viewModel.GenerateProjectCommand.ExecuteAsync(null);

                Assert.True(viewModel.ProjectsScreen.HasProjectHistoryError);
                Assert.Contains("impossible d’enregistrer", viewModel.ProjectsScreen.ProjectHistoryError, StringComparison.Ordinal);
                Assert.Contains("Projet créé", viewModel.GenerationMessage, StringComparison.Ordinal);
                Assert.DoesNotContain("Échec", viewModel.GenerationMessage, StringComparison.Ordinal);
                Assert.Equal(legacy, Assert.Single(viewModel.ProjectsScreen.RecentProjects));
            }

            Assert.Equal(legacy, Assert.Single(await new LocalProjectHistoryStore(historyPath).LoadAsync([])));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task NetworkTemplateRequiresSeparateExplicitPermission()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var viewModel = CreateViewModel();
            viewModel.NewProjectName = "WebDemo";
            viewModel.OutputDirectory = outputDirectory;
            viewModel.SelectedTemplate = viewModel.AvailableTemplates
                .Single(template => template.Framework.Id == "react");

            await viewModel.PreviewProjectPlanCommand.ExecuteAsync(null);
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
    public async Task ChangingProjectInputsInvalidatesTheReviewedPlan()
    {
        var outputDirectory = CreateTemporaryDirectory();
        try
        {
            var viewModel = CreateViewModel();
            viewModel.NewProjectName = "DemoApi";
            viewModel.OutputDirectory = outputDirectory;
            await viewModel.PreviewProjectPlanCommand.ExecuteAsync(null);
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

    private static MainWindowViewModel CreatePaginatedViewModel(int count, int favoriteCount = 0)
    {
        var frameworks = Enumerable.Range(0, count).Select(index => new
        {
            id = $"framework-{index:00}",
            name = $"Framework {index:00}",
            language = index < 12 ? "C#" : "Python",
            category = index < 12 ? "Web" : "Data",
            description = "Example",
            documentationUrl = "https://example.com/",
            creationCommand = "example",
            supportLevel = "reference"
        });
        using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(frameworks));
        var favorites = Enumerable.Range(0, favoriteCount).Select(index => $"framework-{index:00}").ToArray();
        return new MainWindowViewModel(
            FrameworkCatalog.Load(stream), null, new FakeProjectGenerationService(),
            preferences: new LocalPreferences("Sombre", favorites));
    }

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
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-desktop-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class FakeProjectGenerationService : IProjectGenerationService
    {
        public ProjectGenerationPlan? LastPlan { get; private set; }

        public bool LastAllowNetwork { get; private set; }

        public bool ReportOutput { get; init; }

        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan,
            bool allowNetwork,
            CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastPlan = plan;
            LastAllowNetwork = allowNetwork;
            if (ReportOutput)
            {
                progress?.Report(new(ProjectGenerationOutputStream.StandardOutput, "Sortie en cours"));
                progress?.Report(new(ProjectGenerationOutputStream.StandardError, "Avertissement de test"));
            }

            return Task.FromResult(new ProjectGenerationResult(plan.TargetPath, "Génération terminée.", string.Empty));
        }
    }
}
