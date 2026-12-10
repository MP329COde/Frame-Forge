using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;
using System.Text.Json;

namespace FrameForge.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var (catalog, error) = LoadCatalog();
            var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));
            var activityStore = new LocalActivityStore();
            var generationService = new AuditedProjectGenerationService(
                new LocalProjectGenerationService(generator), activityStore);
            var preferencesStore = new LocalPreferencesStore();
            var (preferences, preferencesError) = LoadPreferences(preferencesStore);
            var viewModel = new MainWindowViewModel(
                catalog,
                error,
                generationService,
                preferencesError is null ? preferencesStore : null,
                preferences,
                preferencesError,
                new LocalProjectHistoryStore(),
                new LocalProjectTemplateStore(),
                frameworkRecipeStore: new LocalFrameworkRecipeStore(),
                activityStore: activityStore,
                sessionStartup: new LocalSessionStartup());
            generationService.JournalFailure += (_, _) => Dispatcher.UIThread.Post(() =>
                viewModel.ShowToast(
                    "Le journal d’activité n’a pas pu être écrit. Le résultat de la génération reste inchangé.",
                    ToastSeverity.Warning));
            Task.Run(viewModel.ProjectsScreen.LoadProjectHistoryAsync).GetAwaiter().GetResult();
            desktop.MainWindow = new MainWindow(viewModel);
            _ = viewModel.HomeScreen.RefreshLocalDiagnosticCommand.ExecuteAsync(null);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static (FrameworkCatalog? Catalog, string? Error) LoadCatalog()
    {
        var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json");
        try
        {
            using var stream = File.OpenRead(catalogPath);
            return (FrameworkCatalog.Load(stream), null);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException)
        {
            return (null, $"Le catalogue local est indisponible. Vérifiez le fichier catalog/frameworks.json. Détail : {exception.Message}");
        }
    }

    private static (LocalPreferences Preferences, string? Error) LoadPreferences(
        LocalPreferencesStore preferencesStore)
    {
        try
        {
            var preferences = Task.Run(() => preferencesStore.LoadAsync()).GetAwaiter().GetResult();
            return (preferences, null);
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or JsonException)
        {
            return (
                new LocalPreferences("Sombre", Array.Empty<string>()),
                $"Les préférences locales n’ont pas pu être lues. Les modifications ne seront pas enregistrées tant que ce fichier n’est pas corrigé : {exception.Message}");
        }
    }
}
