using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Desktop.Services;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class TerminalScreenViewModel(
    MainWindowViewModel shell,
    FrameForgeReadOnlyTerminal terminal) : ScreenViewModel(shell)
{
    [ObservableProperty]
    private string commandLine = string.Empty;

    [ObservableProperty]
    private string output = "Tapez frameforge --help pour voir les commandes disponibles.";

    [ObservableProperty]
    private string status = "Prêt — lecture seule, sans shell système.";

    [ObservableProperty]
    private bool isRunning;

    [ObservableProperty]
    private bool hasFailed;

    public override bool IsActive => Shell.IsTerminalPage;

    public ObservableCollection<string> Suggestions { get; } = new(FrameForgeReadOnlyTerminal.SupportedCommands);

    [RelayCommand(CanExecute = nameof(CanRun), IncludeCancelCommand = true)]
    private async Task RunAsync(CancellationToken cancellationToken)
    {
        IsRunning = true;
        HasFailed = false;
        Status = "Exécution locale en cours…";
        Output = string.Empty;
        try
        {
            var result = await terminal.ExecuteAsync(CommandLine, cancellationToken);
            Output = result.Output;
            Status = result.Succeeded ? "Commande terminée." : "Commande refusée ou diagnostic incomplet.";
        }
        catch (OperationCanceledException)
        {
            Status = "Commande annulée.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                         or InvalidOperationException or ArgumentException
                                         or System.ComponentModel.Win32Exception)
        {
            HasFailed = true;
            Status = "La commande a échoué ; aucun shell système n’a été exécuté.";
            Output = exception.Message;
        }
        finally
        {
            IsRunning = false;
        }
    }

    [RelayCommand]
    private void UseSuggestion(string? suggestion)
    {
        if (!IsRunning && suggestion is not null && FrameForgeReadOnlyTerminal.SupportedCommands.Contains(suggestion))
        {
            CommandLine = suggestion;
        }
    }

    private bool CanRun() => !IsRunning && !string.IsNullOrWhiteSpace(CommandLine);

    partial void OnCommandLineChanged(string value)
    {
        Suggestions.Clear();
        foreach (var suggestion in FrameForgeReadOnlyTerminal.SupportedCommands.Where(suggestion =>
                     suggestion.Contains(value.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            Suggestions.Add(suggestion);
        }

        RunCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsRunningChanged(bool value) => RunCommand.NotifyCanExecuteChanged();
}
