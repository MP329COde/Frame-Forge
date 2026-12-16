using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class ToolsScreenViewModel : ScreenViewModel
{
    private readonly LocalEnvironmentDoctor doctor;
    private readonly LocalRuntimeManager runtimeManager;
    private CancellationTokenSource? cancellation;

    [ObservableProperty]
    private string selectedManager = "Node.js (fnm)";

    [ObservableProperty]
    private string selectedAction = "Installer";

    [ObservableProperty]
    private string version = string.Empty;

    [ObservableProperty]
    private bool isManaging;

    [ObservableProperty]
    private string managementStatus = "Aucune opération lancée.";

    [ObservableProperty]
    private string managementOutput = string.Empty;

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    private string status = "Inventaire non exécuté.";

    [ObservableProperty]
    private bool hasRefreshError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoChecks))]
    private bool hasRefreshed;

    public ToolsScreenViewModel(
        MainWindowViewModel shell,
        LocalEnvironmentDoctor? doctor = null,
        LocalRuntimeManager? runtimeManager = null)
        : base(shell)
    {
        this.doctor = doctor ?? new LocalEnvironmentDoctor();
        this.runtimeManager = runtimeManager ?? new LocalRuntimeManager();
    }

    public override bool IsActive => Shell.IsToolsPage;

    public ObservableCollection<LocalEnvironmentCheck> Checks { get; } = new();

    public IReadOnlyList<string> Managers { get; } = ["Node.js (fnm)", "Python (uv)", "Rust (rustup)"];

    public IReadOnlyList<string> Actions => SelectedManager == "Python (uv)"
        ? ["Installer", "Mettre à jour"]
        : ["Installer", "Mettre à jour", "Désinstaller"];

    public bool HasNoChecks => HasRefreshed && !IsRefreshing && !HasRefreshError && Checks.Count == 0;

    public bool CanEdit => !IsManaging && !IsRefreshing;

    public bool CanStop => IsManaging && cancellation is not null && !cancellation.IsCancellationRequested;

    public string OperationPreview
    {
        get
        {
            try
            {
                return Describe(CreateOperation());
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                if (string.IsNullOrWhiteSpace(Version))
                {
                    return "Opération indisponible : saisissez une version exacte pour préparer l’opération.";
                }

                var reason = System.Text.RegularExpressions.Regex.Replace(
                    exception.Message, @"\s*\([^()]*'[^']*'\)\s*$", string.Empty);
                return $"Opération indisponible : {reason}";
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        IsRefreshing = true;
        HasRefreshError = false;
        Status = "Vérification locale en cours…";
        Checks.Clear();
        try
        {
            var diagnostic = await doctor.CheckAsync(cancellationToken);
            foreach (var check in diagnostic.Checks.Where(check => check.Name != "Modèle Avalonia"))
            {
                Checks.Add(check);
            }

            Status = "Diagnostic local terminé.";
        }
        catch (OperationCanceledException)
        {
            Status = "Diagnostic local annulé ; aucun inventaire courant.";
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidOperationException
                or System.ComponentModel.Win32Exception)
        {
            HasRefreshError = true;
            Status = $"Diagnostic local impossible : {exception.Message}";
        }
        finally
        {
            HasRefreshed = true;
            IsRefreshing = false;
            OnPropertyChanged(nameof(HasNoChecks));
        }
    }

    [RelayCommand(CanExecute = nameof(CanManage))]
    private async Task ManageAsync()
    {
        RuntimeOperation operation;
        string description;
        try
        {
            operation = CreateOperation();
            description = Describe(operation);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            ManagementStatus = exception.Message;
            return;
        }

        IsManaging = true;
        ManagementOutput = string.Empty;
        try
        {
            bool confirmed;
            try
            {
                confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                    "Confirmer l’opération runtime",
                    $"{SelectedAction} : {operation.Version}\n{description}\n\nConfirmez cette opération uniquement.",
                    "Confirmer"));
            }
            catch (Exception exception) when (
                exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                ManagementStatus = $"Confirmation impossible : {exception.Message}";
                return;
            }
            if (!confirmed)
            {
                ManagementStatus = "Opération non confirmée ; aucune commande de gestion lancée.";
                return;
            }

            using var source = new CancellationTokenSource();
            cancellation = source;
            NotifyCommands();
            ManagementStatus = "Opération en cours…";
            try
            {
                var result = await runtimeManager.ExecuteAsync(operation, source.Token);
                ManagementOutput = $"Sortie standard :\n{result.StandardOutput}\nErreur standard :\n{result.StandardError}";
                ManagementStatus = source.IsCancellationRequested && !result.Started
                    && result.FailureDetails == "Opération interrompue."
                    ? $"Opération interrompue ; l’état local peut avoir changé. {result.FailureDetails}"
                    : result.Started && result.ExitCode == 0
                        ? "Commande terminée avec le code 0."
                        : $"Commande échouée (code {result.ExitCode?.ToString() ?? "inconnu"}) : {result.GetFailureDetails("aucun détail fourni")}";
            }
            catch (OperationCanceledException) when (source.IsCancellationRequested)
            {
                ManagementStatus = "Opération interrompue ; l’état local peut avoir changé. Actualisez le diagnostic.";
            }
            catch (Exception exception) when (
                exception is ArgumentException or InvalidOperationException or IOException
                    or UnauthorizedAccessException or System.ComponentModel.Win32Exception
                    or System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                ManagementStatus = $"Opération impossible : {exception.Message}";
            }
            finally
            {
                cancellation = null;
                Checks.Clear();
                Status = "Inventaire périmé ; actualisez le diagnostic.";
            }
        }
        finally
        {
            IsManaging = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        ManagementStatus = "Arrêt en cours…";
        cancellation?.Cancel();
        NotifyCommands();
    }

    private static string Describe(RuntimeOperation operation)
    {
        var command = LocalRuntimeManager.Resolve(operation);
        var effect = operation.Action == RuntimeAction.Uninstall
            ? "Suppression locale ; l’état actif/par défaut sera revérifié avant le lancement. D’autres sessions peuvent utiliser cette version."
            : "Peut télécharger des fichiers depuis les sources configurées du gestionnaire. fnm ou rustup peuvent définir une première version par défaut.";
        return $"Exécutable : {command.Executable}\nArguments : {string.Join(" · ", command.Arguments)}\n{effect}";
    }

    private RuntimeOperation CreateOperation()
    {
        var manager = SelectedManager switch
        {
            "Node.js (fnm)" => RuntimeManager.Fnm,
            "Python (uv)" => RuntimeManager.Uv,
            "Rust (rustup)" => RuntimeManager.Rustup,
            _ => throw new ArgumentException("Gestionnaire non autorisé.")
        };
        var action = SelectedAction switch
        {
            "Installer" => RuntimeAction.Install,
            "Mettre à jour" => RuntimeAction.Update,
            "Désinstaller" => RuntimeAction.Uninstall,
            _ => throw new ArgumentException("Action non autorisée.")
        };
        return new RuntimeOperation(manager, action, Version);
    }

    private bool CanRefresh() => !IsRefreshing && !IsManaging;

    private bool CanManage() => !IsRefreshing && !IsManaging;

    partial void OnSelectedManagerChanged(string value)
    {
        OnPropertyChanged(nameof(Actions));
        if (!Actions.Contains(SelectedAction))
        {
            SelectedAction = "Installer";
        }

        OnPropertyChanged(nameof(OperationPreview));
    }

    partial void OnSelectedActionChanged(string value) => OnPropertyChanged(nameof(OperationPreview));

    partial void OnVersionChanged(string value) => OnPropertyChanged(nameof(OperationPreview));

    partial void OnIsRefreshingChanged(bool value) => NotifyCommands();

    partial void OnIsManagingChanged(bool value) => NotifyCommands();

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanStop));
        RefreshCommand.NotifyCanExecuteChanged();
        ManageCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }
}
