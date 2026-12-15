using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class ServicesScreenViewModel : ScreenViewModel
{
    public const string PageName = "Services";
    public const string MailpitUrl = "http://127.0.0.1:8025";
    private readonly IContainerServiceLifecycle lifecycle;
    private CancellationTokenSource? cancellation;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string status = "Actualisez pour vérifier les services locaux.";

    private bool hasError;
    private bool isNetworkRefused;
    private bool hasInventoryAttempt;

    private void SetOutcome(bool error, bool networkRefused)
    {
        hasError = error;
        isNetworkRefused = networkRefused;
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(IsNetworkRefused));
        OnPropertyChanged(nameof(HasNoServices));
    }

    [ObservableProperty]
    private string logs = string.Empty;

    [ObservableProperty]
    private int? activeContainerCount;

    public ServicesScreenViewModel(MainWindowViewModel shell, IContainerServiceLifecycle? lifecycle = null) : base(shell)
    {
        this.lifecycle = lifecycle ?? new ContainerServiceLifecycle();
    }

    public override bool IsActive => Shell.CurrentPage == PageName;
    public ObservableCollection<ContainerServiceStatus> Services { get; } = [];
    public bool CanOperate => !IsBusy;
    public bool CanCancel => IsBusy && cancellation is not null && !cancellation.IsCancellationRequested;
    public bool HasNoServices => !IsBusy && !HasError && Services.Count == 0 && hasInventoryAttempt;
    public bool IsLoading => IsBusy;
    public bool HasError => hasError;
    public bool IsNetworkRefused => isNetworkRefused;
    public bool HasLogs => !string.IsNullOrEmpty(Logs);

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.CurrentPage))
        {
            if (IsActive && !IsBusy)
            {
                _ = RefreshAsync();
            }
            else if (!IsActive)
            {
                Logs = string.Empty;
                cancellation?.Cancel();
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    public async Task RefreshAsync()
    {
        IsBusy = true;
        SetOutcome(false, false);
        ActiveContainerCount = null;
        using var source = new CancellationTokenSource();
        cancellation = source;
        NotifyCommands();
        Status = "Vérification locale en cours…";
        try
        {
            var results = await lifecycle.ListAsync(source.Token);
            source.Token.ThrowIfCancellationRequested();
            ApplyInventory(results);
            Status = ActiveContainerCount is null
                ? "Inventaire du profil indisponible ou non vérifié."
                : "État local actualisé ; PostgreSQL et Redis se pilotent depuis la CLI.";
        }
        catch (OperationCanceledException)
        {
            Status = "Actualisation annulée ; l'état affiché peut être périmé.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SetOutcome(true, false);
            Status = $"Actualisation impossible : {exception.Message}";
        }
        finally
        {
            cancellation = null;
            hasInventoryAttempt = true;
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private Task StartAsync() => ManageAsync("up", false);

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private Task StartAllAsync() => ManageAsync("up", true);

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private Task StopAsync() => ManageAsync("down", false);

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private Task ReadLogsAsync() => ManageAsync("logs", false);

    [RelayCommand(CanExecute = nameof(HasLogs))]
    private void ClearLogs() => Logs = string.Empty;

    [RelayCommand(CanExecute = nameof(CanOperate))]
    private Task CopyUrlAsync() => Shell.CopyTextCommand.ExecuteAsync(MailpitUrl);

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        Status = "Annulation demandée ; une opération déjà acceptée par Docker peut continuer.";
        cancellation?.Cancel();
        NotifyCommands();
    }

    private async Task ManageAsync(string action, bool all)
    {
        IsBusy = true;
        SetOutcome(false, false);
        if (action != "logs")
        {
            ActiveContainerCount = null;
        }
        using var source = new CancellationTokenSource();
        cancellation = source;
        NotifyCommands();
        try
        {
            var plan = lifecycle.Describe("mailpit", action);
            if (action == "logs")
            {
                Logs = string.Empty;
                var accepted = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                    "Afficher les journaux privés", $"{plan}\nLes journaux peuvent contenir des informations privées.", "Afficher"));
                source.Token.ThrowIfCancellationRequested();
                if (!accepted)
                {
                    Status = "Lecture des journaux annulée.";
                    return;
                }
            }
            else
            {
                var allNote = all ? "\nSeul Mailpit est disponible ; PostgreSQL et Redis se pilotent depuis la CLI." : string.Empty;
                var confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                    "Confirmer le plan du service", $"{plan}{allNote}", "Confirmer"));
                source.Token.ThrowIfCancellationRequested();
                if (!confirmed)
                {
                    Status = "Opération non confirmée ; aucune commande exécutée.";
                    return;
                }

                if (action == "up")
                {
                    var network = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                        "Autoriser le réseau", "Docker peut télécharger l'image épinglée depuis le registre. Autoriser cet accès réseau ?", "Autoriser"));
                    source.Token.ThrowIfCancellationRequested();
                    if (!network)
                    {
                        SetOutcome(false, true);
                        Status = "Accès réseau refusé ; aucune commande exécutée.";
                        return;
                    }
                }
            }

            Status = "Opération locale en cours…";
            var result = await lifecycle.ExecuteAsync("mailpit", action, false, true, action == "up", source.Token);
            source.Token.ThrowIfCancellationRequested();
            if (action == "logs" && result.Success)
            {
                Logs = result.Message;
                Status = "Journaux privés chargés.";
            }
            else
            {
                Status = result.Message;
            }

            if (action != "logs")
            {
                var results = await lifecycle.ListAsync(source.Token);
                source.Token.ThrowIfCancellationRequested();
                ApplyInventory(results);
            }
        }
        catch (OperationCanceledException)
        {
            Status = "Opération annulée ; l'état peut avoir changé. Actualisez avant de réessayer.";
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SetOutcome(true, false);
            Status = $"Opération impossible : {exception.Message}";
        }
        finally
        {
            cancellation = null;
            IsBusy = false;
        }
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(HasNoServices));
        NotifyCommands();
    }
    partial void OnLogsChanged(string value)
    {
        OnPropertyChanged(nameof(HasLogs));
        ClearLogsCommand.NotifyCanExecuteChanged();
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanOperate));
        OnPropertyChanged(nameof(CanCancel));
        RefreshCommand.NotifyCanExecuteChanged();
        StartCommand.NotifyCanExecuteChanged();
        StartAllCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        ReadLogsCommand.NotifyCanExecuteChanged();
        CopyUrlCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    private void ApplyInventory(IReadOnlyList<ContainerServiceStatus> results)
    {
        Services.Clear();
        foreach (var service in results)
        {
            Services.Add(service);
        }

        var mailpit = results.Where(service => service.Id == "mailpit").ToArray();
        ActiveContainerCount = mailpit.Length == 1
            ? mailpit[0].State switch
            {
                "actif" => 1,
                "arrêté" or "absent" or "absent : profil non initialisé" => 0,
                _ => null
            }
            : null;
    }
}
