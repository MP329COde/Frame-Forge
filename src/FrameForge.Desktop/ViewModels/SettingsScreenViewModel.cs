using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FrameForge.Desktop.ViewModels;

public sealed record KeyboardShortcutViewModel(string Action, string Shortcut);

public sealed partial class SettingsScreenViewModel : ScreenViewModel
{
    public static IReadOnlyList<string> DensityChoices { get; } = Array.AsReadOnly(
        new[] { "Confortable", "Compacte" });

    public static IReadOnlyList<string> StartPageChoices { get; } = Array.AsReadOnly(
        new[] { "Accueil", "Projets", "Activité" });

    [ObservableProperty]
    private string exportStatus = "Aucun export effectué.";

    [ObservableProperty]
    private string journalActionStatus = "Les actions du journal demandent toujours confirmation.";

    public SettingsScreenViewModel(MainWindowViewModel shell)
        : base(shell)
    {
        Shortcuts = Array.AsReadOnly(CreateShortcuts(shell).ToArray());
    }

    public override bool IsActive => Shell.IsSettingsPage;

    public IReadOnlyList<KeyboardShortcutViewModel> Shortcuts { get; }

    public IReadOnlyList<string> ThemeOptions => Shell.ThemeOptions;

    public IReadOnlyList<string> DensityOptions => DensityChoices;

    public IReadOnlyList<string> StartPageOptions => StartPageChoices;

    public bool CanExportConfiguration => Shell.CanExportConfiguration;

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
