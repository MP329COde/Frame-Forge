using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record KeyboardShortcutViewModel(string Action, string Shortcut);

public sealed partial class SettingsScreenViewModel : ScreenViewModel
{
    private readonly ISessionStartup? sessionStartup;
    public static IReadOnlyList<string> DensityChoices { get; } = Array.AsReadOnly(
        new[] { "Confortable", "Compacte" });

    public static IReadOnlyList<string> TextScaleChoices { get; } = Array.AsReadOnly(
        new[] { "100 %", "115 %", "130 %", "150 %" });

    public static IReadOnlyList<string> StartPageChoices { get; } = Array.AsReadOnly(
        new[] { "Accueil", "Projets", "Activité" });

    /// <summary>Sections de la navigation latérale, dans l'ordre d'affichage.</summary>
    public static IReadOnlyList<string> SectionChoices { get; } = Array.AsReadOnly(new[]
    {
        "Apparence", "Accessibilité", "Comportement", "Éditeur et terminal",
        "Assistant IA", "Raccourcis", "Configuration"
    });

    [ObservableProperty]
    private string selectedSection = "Apparence";

    [ObservableProperty]
    private string exportStatus = "Aucun export effectué.";

    [ObservableProperty]
    private string journalActionStatus = "Les actions du journal demandent toujours confirmation.";

    [ObservableProperty]
    private bool sessionStartupEnabled;

    [ObservableProperty]
    private string sessionStartupStatus = "Lancement de session indisponible.";

    public SettingsScreenViewModel(MainWindowViewModel shell, ISessionStartup? sessionStartup = null, AiService? aiService = null)
        : base(shell)
    {
        Ai = new AiSettingsViewModel(aiService);
        this.sessionStartup = sessionStartup;
        Shell.ProjectsScreen.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ProjectsScreenViewModel.SelectedTerminal))
            {
                OnPropertyChanged(nameof(SelectedTerminal));
            }
            else if (args.PropertyName == nameof(ProjectsScreenViewModel.TerminalStatus))
            {
                OnPropertyChanged(nameof(TerminalStatus));
            }
        };
        RefreshSessionStartup();
        Shortcuts = Array.AsReadOnly(CreateShortcuts(shell).ToArray());
    }

    public AiSettingsViewModel Ai { get; }

    public override bool IsActive => Shell.IsSettingsPage;

    public IReadOnlyList<KeyboardShortcutViewModel> Shortcuts { get; }

    public IReadOnlyList<string> Sections => SectionChoices;

    public IReadOnlyList<string> ThemeOptions => Shell.ThemeOptions;

    public IReadOnlyList<string> DensityOptions => DensityChoices;

    public IReadOnlyList<string> TextScaleOptions => TextScaleChoices;

    public IReadOnlyList<string> StartPageOptions => StartPageChoices;

    public IReadOnlyList<ProjectTerminal> AvailableTerminals => Shell.ProjectsScreen.AvailableTerminals;

    public ProjectTerminal? SelectedTerminal
    {
        get => Shell.ProjectsScreen.SelectedTerminal;
        set => Shell.ProjectsScreen.SelectedTerminal = value;
    }

    public string TerminalStatus => Shell.ProjectsScreen.TerminalStatus;

    public bool CanExportConfiguration => Shell.CanExportConfiguration;

    public bool CanConfigureSessionStartup => sessionStartup?.IsSupported == true;

    /// <summary>Une section retirée ou inconnue ramène à la première section.</summary>
    partial void OnSelectedSectionChanged(string value)
    {
        if (!SectionChoices.Contains(value, StringComparer.Ordinal))
        {
            SelectedSection = SectionChoices[0];
        }
    }

    [RelayCommand]
    private void ToggleSessionStartup()
    {
        try
        {
            sessionStartup!.SetEnabled(!SessionStartupEnabled);
            RefreshSessionStartup();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            SessionStartupStatus = $"Lancement de session inchangé : {exception.Message}";
        }
    }

    private void RefreshSessionStartup()
    {
        if (!CanConfigureSessionStartup)
        {
            return;
        }
        try
        {
            SessionStartupEnabled = sessionStartup!.IsEnabled();
            SessionStartupStatus = SessionStartupEnabled
                ? "Lancement à l’ouverture de session activé."
                : "Lancement à l’ouverture de session désactivé.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            SessionStartupStatus = $"État du lancement de session inaccessible : {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportConfigurationAsync()
    {
        ExportStatus = "Sélectionnez un nouveau fichier de configuration à créer.";
        try
        {
            if (await Shell.ExportConfigurationAsync())
            {
                ExportStatus = "Configuration exportée. L’historique des projets et les secrets sont exclus.";
            }
            else
            {
                ExportStatus = "Export annulé ; aucun fichier n’a été créé.";
            }
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or InvalidOperationException
                or System.ComponentModel.Win32Exception
                or System.Runtime.InteropServices.COMException
                or NotSupportedException)
        {
            ExportStatus = $"Export impossible : {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task ClearActivityJournalAsync()
    {
        var activity = Shell.ActivityScreen;
        await activity.RefreshActivityAsync();
        if (activity.ClearActivityCommand.CanExecute(null))
        {
            await activity.ClearActivityCommand.ExecuteAsync(null);
        }

        JournalActionStatus = activity.ActivityStatus;
    }

    private static IEnumerable<KeyboardShortcutViewModel> CreateShortcuts(MainWindowViewModel shell)
    {
        var modifier = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";
        yield return new("Ouvrir la palette de commandes", $"{modifier}K");
        if (shell.HasProjectTemplates)
        {
            yield return new("Créer un nouveau projet", $"{modifier}N");
        }

        if (shell.HasCatalog)
        {
            yield return new("Ouvrir le catalogue", $"{modifier}P");
        }

        yield return new("Afficher ou réduire la navigation", $"{modifier}B");
        yield return new("Ouvrir le terminal", $"{modifier}J");
        yield return new("Ouvrir les paramètres", $"{modifier},");
    }
}
