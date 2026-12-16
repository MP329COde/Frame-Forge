using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record ActivityItemViewModel(
    Guid OperationId,
    string Event,
    string OccurredAt);

public sealed partial class ActivityScreenViewModel : ScreenViewModel
{
    public const string PageName = "Activité";
    public const string AllFilter = "Toutes";
    public const string StartedFilter = "Démarrées";
    public const string CompletedFilter = "Terminées";
    public const string FailedFilter = "Échouées";
    public const string CancelledFilter = "Annulées";
    private const int PageSize = 20;

    private readonly IActivityStore? activityStore;
    private bool refreshQueued;
    private bool hasLoaded;

    [ObservableProperty]
    private string selectedFilter = AllFilter;

    [ObservableProperty]
    private string activityStatus = "Actualisez pour lire le journal d’activité local.";

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private int pageIndex;

    [ObservableProperty]
    private int pageCount = 1;

    private int totalEventCount;
    private bool hasLoadError;

    public ActivityScreenViewModel(MainWindowViewModel shell, IActivityStore? activityStore)
        : base(shell)
    {
        this.activityStore = activityStore;
        if (activityStore is null)
        {
            ActivityStatus = "Journal d’activité indisponible : aucun stockage local n’est configuré.";
        }
    }

    public override bool IsActive => Shell.CurrentPage == PageName;

    public ObservableCollection<ActivityItemViewModel> Activities { get; } = new();

    public IReadOnlyList<string> Filters { get; } =
        [AllFilter, StartedFilter, CompletedFilter, FailedFilter, CancelledFilter];

    public bool HasActivities => Activities.Count > 0;

    public bool HasNoActivities => activityStore is not null && hasLoaded && !IsBusy
        && Activities.Count == 0 && !hasLoadError;

    public bool HasLoadError => hasLoadError;

    public bool HasNoStore => activityStore is null;

    private void SetLoadError(bool value)
    {
        hasLoadError = value;
        OnPropertyChanged(nameof(HasLoadError));
        OnPropertyChanged(nameof(HasNoActivities));
    }

    public bool CanGoToPreviousPage => !IsBusy && PageIndex > 0;

    public bool CanGoToNextPage => !IsBusy && PageIndex + 1 < PageCount;

    public bool CanClearActivity => activityStore is not null && !IsBusy && totalEventCount > 0;

    public string PageStatus => $"Page {PageIndex + 1} sur {PageCount}";

    partial void OnSelectedFilterChanged(string value)
    {
        if (PageIndex != 0)
        {
            PageIndex = 0;
        }
        else
        {
            _ = RefreshActivityAsync();
        }
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoActivities));
        NotifyCommandsChanged();
    }

    partial void OnPageIndexChanged(int value)
    {
        OnPropertyChanged(nameof(PageStatus));
        OnPropertyChanged(nameof(CanGoToPreviousPage));
        OnPropertyChanged(nameof(CanGoToNextPage));
        _ = RefreshActivityAsync();
    }

    partial void OnPageCountChanged(int value)
    {
        OnPropertyChanged(nameof(PageStatus));
        OnPropertyChanged(nameof(CanGoToNextPage));
        NotifyCommandsChanged();
    }

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.CurrentPage) && IsActive)
        {
            _ = RefreshActivityAsync();
        }
    }

    [RelayCommand]
    public async Task RefreshActivityAsync()
    {
        if (activityStore is null)
        {
            return;
        }

        if (IsBusy)
        {
            refreshQueued = true;
            return;
        }

        IsBusy = true;
        SetLoadError(false);
        ActivityStatus = "Lecture du journal d’activité local…";
        try
        {
            do
            {
                refreshQueued = false;
                var page = await activityStore.LoadPageAsync(
                    ToFilter(SelectedFilter),
                    PageIndex,
                    PageSize);
                PageIndex = page.PageIndex;
                PageCount = page.PageCount;
                totalEventCount = page.TotalEventCount;
                ReplaceActivities(page.Items);
                hasLoaded = true;
                ActivityStatus = page.TotalCount == 0
                    ? "Aucune activité enregistrée pour ce filtre."
                    : $"{page.TotalCount} événement(s) dans le journal local.";
            } while (refreshQueued);
        }
        catch (Exception exception) when (IsStoreError(exception))
        {
            hasLoaded = false;
            SetLoadError(true);
            Activities.Clear();
            OnPropertyChanged(nameof(HasActivities));
            ActivityStatus = "Impossible de lire le journal d’activité local.";
        }
        finally
        {
            IsBusy = false;
            NotifyCommandsChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoToPreviousPage))]
    private void PreviousPage() => PageIndex--;

    [RelayCommand(CanExecute = nameof(CanGoToNextPage))]
    private void NextPage() => PageIndex++;

    [RelayCommand(CanExecute = nameof(CanClearActivity))]
    private async Task ClearActivityAsync()
    {
        if (activityStore is null || totalEventCount == 0 || IsBusy)
        {
            return;
        }

        IsBusy = true;
        SetLoadError(false);
        try
        {
            var confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                "Effacer le journal d’activité",
                "Cette action effacera uniquement les événements locaux. Les projets et leurs fichiers ne seront pas supprimés.",
                "Effacer le journal"));
            if (!confirmed)
            {
                ActivityStatus = "Effacement annulé ; journal conservé.";
                return;
            }

            await activityStore.ClearAsync();
            PageIndex = 0;
            PageCount = 1;
            totalEventCount = 0;
            Activities.Clear();
            hasLoaded = true;
            ActivityStatus = "Le journal d’activité local est vide.";
            OnPropertyChanged(nameof(HasActivities));
            OnPropertyChanged(nameof(HasNoActivities));
            OnPropertyChanged(nameof(CanClearActivity));
        }
        catch (Exception exception) when (IsStoreError(exception))
        {
            SetLoadError(true);
            ActivityStatus = "Impossible de confirmer ou d’effacer le journal d’activité local ; les entrées sont conservées.";
        }
        finally
        {
            IsBusy = false;
            NotifyCommandsChanged();
            if (refreshQueued)
            {
                refreshQueued = false;
                await RefreshActivityAsync();
            }
        }
    }

    private void ReplaceActivities(IEnumerable<ActivityEvent> events)
    {
        Activities.Clear();
        foreach (var activityEvent in events)
        {
            Activities.Add(new ActivityItemViewModel(
                activityEvent.OperationId,
                Label(activityEvent.Kind),
                activityEvent.OccurredAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)));
        }

        OnPropertyChanged(nameof(HasActivities));
        OnPropertyChanged(nameof(HasNoActivities));
        OnPropertyChanged(nameof(CanClearActivity));
        NotifyCommandsChanged();
    }

    private void NotifyCommandsChanged()
    {
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
        ClearActivityCommand.NotifyCanExecuteChanged();
    }

    private static ActivityFilter ToFilter(string value) => value switch
    {
        StartedFilter => ActivityFilter.Started,
        CompletedFilter => ActivityFilter.Completed,
        FailedFilter => ActivityFilter.Failed,
        CancelledFilter => ActivityFilter.Cancelled,
        _ => ActivityFilter.All
    };

    private static string Label(ActivityEventKind kind) => kind switch
    {
        ActivityEventKind.Started => "Génération démarrée",
        ActivityEventKind.Completed => "Génération terminée",
        ActivityEventKind.Failed => "Génération échouée",
        ActivityEventKind.Cancelled => "Génération annulée",
        _ => "Événement inconnu"
    };

    private static bool IsStoreError(Exception exception) =>
        exception is ActivityStoreException or IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException;
}
