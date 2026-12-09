using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

internal static class UiTestApplication
{
    public static MainWindow CreateWindow(string storageDirectory, string theme = "Sombre")
    {
        var viewModel = new MainWindowViewModel(
            FrameworkCatalog.LoadEmbedded(),
            catalogError: null,
            new NoProjectGeneration(),
            projectHistoryStore: new LocalProjectHistoryStore(Path.Combine(storageDirectory, "history.db")),
            projectTemplateStore: new LocalProjectTemplateStore(Path.Combine(storageDirectory, "templates")),
            localEnvironmentDoctor: new LocalEnvironmentDoctor(new NoDiagnosticCommands()),
            frameworkRecipeStore: new LocalFrameworkRecipeStore(Path.Combine(storageDirectory, "recipes")),
            activityStore: new LocalActivityStore(Path.Combine(storageDirectory, "activity.db")),
            sessionStartup: new NoSessionStartup());
        viewModel.SelectedTheme = theme;
        return new MainWindow(viewModel);
    }

    public static void Navigate(MainWindowViewModel viewModel, string page)
    {
        if (page == "Personnel")
        {
            viewModel.NavigateToCatalogCommand.Execute(null);
            viewModel.CatalogScreen.SelectedCategory = "Personnel";
            return;
        }

        if (page == "Fiche")
        {
            viewModel.OpenFrameworkDetailsCommand.Execute(
                viewModel.CatalogScreen.FindFrameworkCard("asp-net-core"));
            return;
        }

        if (page == "Comparer")
        {
            viewModel.CompareScreen.ToggleComparisonCommand.Execute(
                viewModel.CatalogScreen.FindFrameworkCard("asp-net-core"));
            viewModel.CompareScreen.ToggleComparisonCommand.Execute(
                viewModel.CatalogScreen.FindFrameworkCard("avalonia"));
        }

        var navigationCommand = page switch
        {
            "Accueil" => viewModel.NavigateHomeCommand,
            "Projets" => viewModel.NavigateToProjectsCommand,
            "Dépendances" => viewModel.NavigateToDependenciesCommand,
            "Outils" => viewModel.NavigateToToolsCommand,
            "Diagnostic" => viewModel.NavigateToDiagnosticsCommand,
            "Décrire" => viewModel.NavigateToDescriptionCommand,
            "Modèles" => viewModel.NavigateToTemplatesCommand,
            "Brouillon" => viewModel.NavigateToFrameworkDraftCommand,
            "Comparer" => viewModel.NavigateToCompareCommand,
            "Assistant" => viewModel.NavigateToNewProjectCommand,
            "Catalogue" => viewModel.NavigateToCatalogCommand,
            "Documentation" => viewModel.NavigateToDocumentationCommand,
            "Terminal" => viewModel.NavigateToTerminalCommand,
            "Activité" => viewModel.NavigateToActivityCommand,
            "Paramètres" => viewModel.NavigateToSettingsCommand,
            _ => throw new ArgumentOutOfRangeException(nameof(page), page, "Écran de test inconnu.")
        };
        navigationCommand.Execute(null);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false,
                ShouldRenderOnUIThread = true
            })
            .UseSkia()
            .WithInterFont();

    private sealed class NoSessionStartup : ISessionStartup
    {
        public bool IsSupported => false;

        public bool IsEnabled() => false;

        public void SetEnabled(bool enabled) =>
            throw new InvalidOperationException("Les tests ne modifient pas le démarrage de la session.");
    }

    private sealed class NoProjectGeneration : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan,
            bool allowNetwork,
            CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null) =>
            throw new InvalidOperationException("La génération n’est pas utilisée par ces tests d’interface.");
    }

    private sealed class NoDiagnosticCommands : ILocalDiagnosticCommandRunner
    {
        public Task<DiagnosticCommandResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new DiagnosticCommandResult(
                Started: false,
                ExitCode: null,
                StandardOutput: string.Empty,
                StandardError: string.Empty,
                FailureDetails: "Exécution désactivée pendant le test d’interface."));
    }
}
