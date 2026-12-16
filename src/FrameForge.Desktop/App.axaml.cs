using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using FrameForge.Desktop.Design;
using FrameForge.Desktop.Views;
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
            // La configuration est un petit fichier local : on la lit avant l'écran d'ouverture pour que
            // celui-ci respecte déjà le thème et la réduction des animations choisis.
            var preferencesStore = new LocalPreferencesStore();
            var (preferences, preferencesError) = LoadPreferences(preferencesStore);
            var systemReducesMotion = SystemMotionPreference.ReducesMotion();
            RequestedThemeVariant = preferences.Theme switch
            {
                "Clair" => ThemeVariant.Light,
                "Contraste élevé" => FrameForgeThemeVariants.HighContrast,
                _ => ThemeVariant.Dark
            };
            var splash = new SplashWindow();
            splash.Classes.Set(Motion.ReduceMotionClass, preferences.ReduceMotion || systemReducesMotion);
            desktop.MainWindow = splash;
            _ = StartAsync(desktop, splash, preferencesStore, preferences, preferencesError, systemReducesMotion);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        SplashWindow splash,
        LocalPreferencesStore preferencesStore,
        LocalPreferences preferences,
        string? preferencesError,
        bool systemReducesMotion)
    {
        try
        {
            var main = await StartupSequence.RunAsync(
                splash,
                () => CreateMainWindowAsync(preferencesStore, preferences, preferencesError, systemReducesMotion),
                main => desktop.MainWindow = main);
            // La fenêtre principale est déjà affichée : l'assistant ne retarde jamais l'ouverture.
            if (main.DataContext is MainWindowViewModel shell)
            {
                if (shell.SetupWizard.ShouldOpenAtFirstLaunch)
                {
                    _ = shell.SetupWizard.OpenAsync();
                }
                else
                {
                    _ = shell.SetupWizard.RefreshReminderAsync();
                }
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"FrameForge n'a pas pu démarrer : {exception.Message}");
            desktop.Shutdown(1);
        }
    }

    private static async Task<Window> CreateMainWindowAsync(
        LocalPreferencesStore preferencesStore,
        LocalPreferences preferences,
        string? preferencesError,
        bool systemReducesMotion)
    {
        var (catalog, error) = await Task.Run(LoadCatalog);
        var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));
        var activityStore = new LocalActivityStore();
        var generationService = new AuditedProjectGenerationService(
            new LocalProjectGenerationService(generator), activityStore);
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
            sessionStartup: new LocalSessionStartup())
        {
            SystemReducesMotion = systemReducesMotion
        };
        generationService.JournalFailure += (_, _) => Dispatcher.UIThread.Post(() =>
            viewModel.ShowToast(
                "Le journal d’activité n’a pas pu être écrit. Le résultat de la génération reste inchangé.",
                ToastSeverity.Warning));
        await Task.Run(viewModel.ProjectsScreen.LoadProjectHistoryAsync);
        var window = new MainWindow(viewModel);
        _ = viewModel.HomeScreen.RefreshLocalDiagnosticCommand.ExecuteAsync(null);
        return window;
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
