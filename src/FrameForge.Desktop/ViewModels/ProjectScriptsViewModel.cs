using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public interface IProjectScriptService
{
    public Task<int> RunAsync(string script, string projectDirectory, TextWriter output, TextWriter error, CancellationToken cancellationToken);
}

public sealed class LocalProjectScriptService : IProjectScriptService
{
    public Task<int> RunAsync(string script, string projectDirectory, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        new LocalProjectScriptRunner().RunDotnetAsync(script, projectDirectory, output, error, cancellationToken);
}

public sealed partial class ProjectScriptsViewModel : ObservableObject
{
    private const int MaximumOutputLength = 100_000;
    private readonly IProjectScriptService service;
    private CancellationTokenSource? cancellation;
    private int selectionVersion;
    private RecentProject? project;

    [ObservableProperty]
    private string? selectedScript;

    [ObservableProperty]
    private bool isRunning;

    [ObservableProperty]
    private string status = "Sélectionnez un projet local.";

    [ObservableProperty]
    private string output = string.Empty;

    public ProjectScriptsViewModel(IProjectScriptService? service = null) =>
        this.service = service ?? new LocalProjectScriptService();

    public ObservableCollection<string> AvailableScripts { get; } = new();

    public bool CanRun => !IsRunning && project is not null && SelectedScript is not null
        && AvailableScripts.Contains(SelectedScript);

    public bool CanStop => IsRunning && cancellation is not null && !cancellation.IsCancellationRequested;

    public int OutputEnd => Output.Length;

    public void SelectProject(RecentProject? value)
    {
        if (Equals(project, value))
        {
            return;
        }

        selectionVersion++;
        cancellation?.Cancel();
        project = value;
        Output = string.Empty;
        AvailableScripts.Clear();
        SelectedScript = null;
        if (value is null)
        {
            Status = "Sélectionnez un projet local.";
        }
        else
        {
            try
            {
                var command = LocalProjectScriptResolver.Resolve("build", value.ProjectPath);
                if (command.ProcessCommand.Executable != "dotnet")
                {
                    Status = "Seuls les projets .NET sont pris en charge ici ; Vite exécute un fichier JavaScript local au projet.";
                }
                else
                {
                    foreach (var script in new[] { "build", "test", "run" })
                    {
                        AvailableScripts.Add(script);
                    }

                    SelectedScript = AvailableScripts[0];
                    Status = "Commandes .NET prédéfinies, sans restauration automatique.";
                }
            }
            catch (Exception exception) when (IsProjectException(exception))
            {
                Status = $"Projet non pris en charge ou inaccessible : {exception.Message}";
            }
        }

        NotifyCommands();
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        var currentProject = project;
        var script = SelectedScript;
        if (currentProject is null || script is null || !CanRun)
        {
            return;
        }

        var version = ++selectionVersion;
        Output = string.Empty;
        using var source = new CancellationTokenSource();
        cancellation = source;
        IsRunning = true;
        Status = $"Exécution de {script} pour {currentProject.ProjectName}…";
        var context = SynchronizationContext.Current;
        using var stdout = new OutputWriter(line => PostOutput(context, version, "SORTIE", line));
        using var stderr = new OutputWriter(line => PostOutput(context, version, "ERREUR", line));
        try
        {
            // Revalidate immediately before starting, including the project kind.
            if (LocalProjectScriptResolver.Resolve(script, currentProject.ProjectPath).ProcessCommand.Executable != "dotnet")
            {
                throw new InvalidDataException("Ce type de projet n’est pas pris en charge.");
            }

            var exitCode = await service.RunAsync(script, currentProject.ProjectPath, stdout, stderr, source.Token);
            if (version == selectionVersion)
            {
                Status = $"Commande terminée avec le code {exitCode}.";
            }
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            if (version == selectionVersion)
            {
                Status = "Commande arrêtée.";
            }
        }
        catch (Exception exception) when (IsProjectException(exception) || exception is Win32Exception)
        {
            if (version == selectionVersion)
            {
                Status = $"Impossible d’exécuter la commande : {exception.Message}";
            }
        }
        finally
        {
            cancellation = null;
            IsRunning = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        cancellation?.Cancel();
        Status = "Arrêt en cours…";
        NotifyCommands();
    }

    partial void OnSelectedScriptChanged(string? value) => NotifyCommands();

    partial void OnIsRunningChanged(bool value) => NotifyCommands();

    partial void OnOutputChanged(string value) => OnPropertyChanged(nameof(OutputEnd));

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanRun));
        OnPropertyChanged(nameof(CanStop));
        RunCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    private void PostOutput(SynchronizationContext? context, int version, string stream, string line)
    {
        void Append()
        {
            if (version != selectionVersion)
            {
                return;
            }

            var text = $"{stream} · {line}{Environment.NewLine}";
            Output += text.Length > MaximumOutputLength ? text[^MaximumOutputLength..] : text;
            if (Output.Length > MaximumOutputLength)
            {
                Output = Output[^MaximumOutputLength..];
            }
        }

        if (context is null)
        {
            lock (this)
            {
                Append();
            }
        }
        else
        {
            context.Post(_ => Append(), null);
        }
    }

    private static bool IsProjectException(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or InvalidOperationException or JsonException or System.Security.SecurityException;

    private sealed class OutputWriter(Action<string> writeLine) : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override void WriteLine(string? value)
        {
            if (value is not null)
            {
                writeLine(value);
            }
        }
    }
}
