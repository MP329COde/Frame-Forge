using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class ProjectEnvironmentViewModel : ObservableObject
{
    private RecentProject? project;

    [ObservableProperty]
    private string status = "Sélectionnez un projet local.";

    public ObservableCollection<string> Keys { get; } = new();

    public void SelectProject(RecentProject? value)
    {
        project = value;
        Refresh();
    }

    [RelayCommand]
    private void Refresh()
    {
        Keys.Clear();
        if (project is null)
        {
            Status = "Sélectionnez un projet local.";
            return;
        }

        var result = LocalProjectEnvironmentReader.Read(project.ProjectPath);
        foreach (var key in result.Keys)
        {
            Keys.Add(key);
        }

        Status = result.Status switch
        {
            ProjectEnvironmentStatus.Success when Keys.Count == 0 => "Le fichier .env ne contient aucune variable.",
            ProjectEnvironmentStatus.Success => "Valeurs masquées ; lecture seule.",
            ProjectEnvironmentStatus.Missing => "Aucun fichier .env dans ce projet.",
            ProjectEnvironmentStatus.Invalid => "Fichier .env mal formé ou trop volumineux ; aucune variable affichée.",
            _ => "Fichier .env ou dossier du projet inaccessible ou non autorisé."
        };
    }
}
