using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class ProjectGitViewModel : ObservableObject, IDisposable
{
    private readonly LocalProjectGitReader reader = new();
    private CancellationTokenSource? cancellation;
    private RecentProject? project;
    private bool disposed;

    [ObservableProperty]
    private string status = "Sélectionnez un projet local.";

    [ObservableProperty]
    private string branch = string.Empty;

    [ObservableProperty]
    private string workingTree = string.Empty;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool hasRepository;

    public ObservableCollection<ProjectGitCommit> Commits { get; } = new();

    public Task LoadingTask { get; private set; } = Task.CompletedTask;

    public void SelectProject(RecentProject? value)
    {
        project = value;
        LoadingTask = LoadAsync();
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadingTask = LoadAsync();

    private async Task LoadAsync()
    {
        cancellation?.Cancel();
        cancellation = null;
        Branch = string.Empty;
        WorkingTree = string.Empty;
        Commits.Clear();
        HasRepository = false;
        IsLoading = false;
        if (disposed || project is null)
        {
            Status = "Sélectionnez un projet local.";
            return;
        }

        using var source = new CancellationTokenSource();
        cancellation = source;
        IsLoading = true;
        Status = "Lecture du dépôt Git local…";
        try
        {
            var result = await reader.ReadAsync(project.ProjectPath, source.Token);
            if (source.IsCancellationRequested)
            {
                return;
            }

            HasRepository = result.Status == ProjectGitStatus.Success;
            if (HasRepository)
            {
                Branch = result.Branch;
                WorkingTree = result.ChangedFiles == 0
                    ? "Arbre de travail propre."
                    : $"{result.ChangedFiles} entrée(s) modifiée(s) ou non suivie(s).";
                foreach (var commit in result.Commits)
                {
                    Commits.Add(commit);
                }
            }

            Status = result.Status switch
            {
                ProjectGitStatus.Success when Commits.Count == 0 => "Aucun commit dans ce dépôt.",
                ProjectGitStatus.Success => "Les 10 derniers commits au maximum · lecture seule.",
                ProjectGitStatus.InvalidPath => "Dossier du projet manquant, inaccessible ou non autorisé.",
                ProjectGitStatus.GitUnavailable => "Git est introuvable ou ne peut pas être exécuté. Installez Git et vérifiez le PATH.",
                ProjectGitStatus.NotRepository => "Ce dossier n’est pas la racine d’un dépôt de travail Git accessible.",
                ProjectGitStatus.TimedOut => "La lecture Git a dépassé le délai de 10 secondes.",
                ProjectGitStatus.OutputLimitExceeded => "La sortie Git dépasse la limite autorisée ; aucun état partiel affiché.",
                _ => "Impossible de lire ce dépôt Git local."
            };
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(cancellation, source))
            {
                cancellation = null;
                IsLoading = false;
            }
        }
    }

    public void Dispose()
    {
        disposed = true;
        SelectProject(null);
    }
}
