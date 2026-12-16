using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record KeyboardShortcutViewModel(string Action, string Shortcut);

public sealed partial class SettingsScreenViewModel : ScreenViewModel
{
    private readonly ISessionStartup? sessionStartup;
    private readonly Lazy<InstanceClient> instanceClient;
    private int instanceOperationInProgress;
    public static IReadOnlyList<string> DensityChoices { get; } = Array.AsReadOnly(
        new[] { "Confortable", "Compacte" });

    public static IReadOnlyList<string> TextScaleChoices { get; } = Array.AsReadOnly(
        new[] { "100 %", "115 %", "130 %", "150 %" });

    public static IReadOnlyList<string> StartPageChoices { get; } = Array.AsReadOnly(
        new[] { "Accueil", "Projets", "Activité" });

    /// <summary>Sections de la navigation latérale, dans l'ordre d'affichage.</summary>
    public static IReadOnlyList<string> SectionChoices { get; } = Array.AsReadOnly(new[]
    {
        "Apparence", "Accessibilité", "Comportement", "Éditeur et terminal", "Dépendances",
        "Assistant IA", "Instance", "Sécurité", "Raccourcis", "Configuration"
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

    [ObservableProperty]
    private string instanceUrl = "";

    [ObservableProperty]
    private string instanceKey = "";

    [ObservableProperty]
    private string instanceStatus = "Aucun test de connexion effectué.";

    public SettingsScreenViewModel(MainWindowViewModel shell, ISessionStartup? sessionStartup = null, InstanceClient? instanceClient = null, AiService? aiService = null)
        : base(shell)
    {
        Ai = new AiSettingsViewModel(aiService);
        this.sessionStartup = sessionStartup;
        this.instanceClient = new(() => instanceClient ?? InstanceClient.CreateDefault());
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

    public bool IsInstanceBusy => Volatile.Read(ref instanceOperationInProgress) != 0;

    public string DependencyNetworkPolicy =>
        "Aucune vérification réseau automatique. Dans Dépendances, le consentement explicite autorise la consultation du paquet sélectionné sur son registre officiel et OSV ; son nom et sa version peuvent être transmis.";

    public string DependencyUpdatePolicy =>
        "Versions stables uniquement, sans changement majeur implicite. La compatibilité n’est pas garantie, notamment en 0.x. Les avis restent non vérifiés si OSV ou une version résolue fiable est indisponible.";

    public string DependencyWritePolicy =>
        "Chaque modification exige un plan et une confirmation : seul le manifeste est modifié, sans mise à jour du verrou, restauration, installation, script ni hook.";

    [RelayCommand]
    private void OpenDependencies() => Shell.NavigateToDependenciesCommand.Execute(null);

    [RelayCommand(CanExecute = nameof(CanStartInstanceOperation))]
    private async Task ConnectInstanceAsync()
    {
        if (!TryBeginInstanceOperation()) return;
        var key = InstanceKey;
        InstanceKey = "";
        try
        {
            InstanceStatus = "Connexion en cours…";
            var result = await instanceClient.Value.LoginAsync(InstanceUrl, key);
            InstanceStatus = result.PreviousSecretCleanupFailed
                ? "Connexion authentifiée enregistrée. Attention : l’ancienne clé n’a pas pu être supprimée du trousseau ; retirez-la manuellement."
                : "Connexion authentifiée enregistrée dans le trousseau natif.";
        }
        catch (InstanceLoginRollbackException)
        {
            InstanceStatus = "Connexion non enregistrée ; la nouvelle clé n’a pas pu être retirée du trousseau. Vérifiez le trousseau manuellement.";
        }
        catch (Exception)
        {
            InstanceStatus = "Connexion impossible. Vérifiez l’URL, la clé, le trousseau et la protection des lectures du serveur.";
        }
        finally { EndInstanceOperation(); }
    }

    [RelayCommand(CanExecute = nameof(CanStartInstanceOperation))]
    private async Task TestInstanceAsync()
    {
        if (!TryBeginInstanceOperation()) return;
        try
        {
            InstanceStatus = "Test de connexion en cours…";
            var status = await instanceClient.Value.StatusAsync(testConnection: true);
            InstanceStatus = status is null ? "Aucune instance connectée." : $"Connexion authentifiée : {status.Url} ; {status.Documents} documents en cache.";
            if (status is not null) InstanceUrl = status.Url;
        }
        catch (Exception)
        {
            InstanceStatus = "Test impossible. Vérifiez la connexion, la clé et la protection des lectures du serveur.";
        }
        finally { EndInstanceOperation(); }
    }

    [RelayCommand(CanExecute = nameof(CanStartInstanceOperation), IncludeCancelCommand = true)]
    private async Task SyncInstanceAsync(CancellationToken cancellationToken)
    {
        if (!TryBeginInstanceOperation()) return;
        try
        {
            InstanceStatus = "Synchronisation en cours…";
            var status = await instanceClient.Value.SyncAsync(cancellationToken);
            InstanceStatus = $"Synchronisation en lecture seule terminée : {status.Documents} documents, curseur {status.Cursor}.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            InstanceStatus = "Synchronisation annulée ; les pages déjà enregistrées sont conservées.";
        }
        catch (Exception)
        {
            InstanceStatus = "Synchronisation impossible ou limite atteinte ; les pages déjà enregistrées sont conservées.";
        }
        finally { EndInstanceOperation(); }
    }

    [RelayCommand(CanExecute = nameof(CanStartInstanceOperation))]
    private async Task LogoutInstanceAsync()
    {
        if (!TryBeginInstanceOperation()) return;
        try
        {
            InstanceStatus = "Déconnexion en cours…";
            await instanceClient.Value.LogoutAsync();
            InstanceKey = "";
            InstanceUrl = "";
            InstanceStatus = "Instance déconnectée et cache supprimé.";
        }
        catch (Exception)
        {
            InstanceStatus = "Déconnexion impossible ; vérifiez le trousseau et le cache.";
        }
        finally { EndInstanceOperation(); }
    }

    private bool CanStartInstanceOperation() => !IsInstanceBusy;

    private bool TryBeginInstanceOperation()
    {
        if (Interlocked.CompareExchange(ref instanceOperationInProgress, 1, 0) != 0) return false;
        NotifyInstanceOperationChanged();
        return true;
    }

    private void EndInstanceOperation()
    {
        Interlocked.Exchange(ref instanceOperationInProgress, 0);
        NotifyInstanceOperationChanged();
    }

    private void NotifyInstanceOperationChanged()
    {
        OnPropertyChanged(nameof(IsInstanceBusy));
        ConnectInstanceCommand.NotifyCanExecuteChanged();
        TestInstanceCommand.NotifyCanExecuteChanged();
        SyncInstanceCommand.NotifyCanExecuteChanged();
        LogoutInstanceCommand.NotifyCanExecuteChanged();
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
