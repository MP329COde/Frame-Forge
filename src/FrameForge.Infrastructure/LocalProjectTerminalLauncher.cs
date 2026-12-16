using System.ComponentModel;
using System.Diagnostics;

namespace FrameForge.Infrastructure;

public sealed record ProjectTerminal(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed record ProjectTerminalLaunchResult(bool Succeeded, string Message);

public sealed class LocalProjectTerminalLauncher
{
    private readonly Func<string, bool> isAvailable;
    private readonly Func<ProcessStartInfo, bool> startProcess;

    public LocalProjectTerminalLauncher()
        : this(IsExecutableAvailable, StartProcess)
    {
    }

    public LocalProjectTerminalLauncher(Func<string, bool> isAvailable, Func<ProcessStartInfo, bool> startProcess)
    {
        ArgumentNullException.ThrowIfNull(isAvailable);
        ArgumentNullException.ThrowIfNull(startProcess);
        this.isAvailable = isAvailable;
        this.startProcess = startProcess;
    }

    public IReadOnlyList<ProjectTerminal> GetAvailableTerminals() =>
        Array.AsReadOnly(GetDefinitions()
            .Where(definition => isAvailable(definition.Executable)
                && definition.Paths.Any(IsCandidateAvailable))
            .Select(definition => definition.Terminal)
            .ToArray());

    public ProjectTerminalLaunchResult Open(string? terminalId, string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath)
            || projectPath.Any(char.IsControl)
            || !Path.IsPathFullyQualified(projectPath))
        {
            return new(false, "Le chemin du projet est invalide.");
        }

        try
        {
            projectPath = Path.GetFullPath(projectPath);
            if (!Directory.Exists(projectPath))
            {
                return new(false, "Le dossier du projet n’existe plus ou n’est pas accessible.");
            }

            if ((File.GetAttributes(projectPath) & FileAttributes.ReparsePoint) != 0)
            {
                return new(false, "Le dossier du projet ne peut pas être un lien symbolique.");
            }

            var definition = GetDefinitions().FirstOrDefault(candidate =>
                string.Equals(candidate.Terminal.Id, terminalId, StringComparison.Ordinal));
            if (definition is null)
            {
                return new(false, "Sélectionnez un terminal pris en charge.");
            }

            var terminalPath = definition.Paths.FirstOrDefault(IsCandidateAvailable);
            if (terminalPath is null || !isAvailable(definition.Executable))
            {
                return new(false, $"Le terminal « {definition.Terminal.Name} » est introuvable ou indisponible.");
            }

            var startInfo = CreateStartInfo(definition, terminalPath, projectPath);
            return startProcess(startInfo)
                ? new(true, $"Terminal « {definition.Terminal.Name} » lancé dans le dossier du projet.")
                : new(false, $"Impossible de démarrer le terminal « {definition.Terminal.Name} ».");
        }
        catch (Exception exception) when (
            exception is Win32Exception
                or IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException
                or InvalidOperationException
                or System.Security.SecurityException)
        {
            return new(false, $"Impossible de lancer le terminal : {exception.Message}");
        }
    }

    private bool IsCandidateAvailable(string path) =>
        Path.IsPathFullyQualified(path) && isAvailable(path);

    private static ProcessStartInfo CreateStartInfo(
        TerminalDefinition definition,
        string terminalPath,
        string projectPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = definition.Executable,
            WorkingDirectory = projectPath,
            UseShellExecute = false
        };

        switch (definition.Terminal.Id)
        {
            case "macos-terminal":
            case "iterm2":
                startInfo.ArgumentList.Add("-a");
                startInfo.ArgumentList.Add(terminalPath);
                startInfo.ArgumentList.Add(projectPath);
                break;
            case "gnome-terminal":
                startInfo.ArgumentList.Add("--working-directory");
                startInfo.ArgumentList.Add(projectPath);
                break;
            case "konsole":
                startInfo.ArgumentList.Add("--workdir");
                startInfo.ArgumentList.Add(projectPath);
                break;
            case "xfce-terminal":
                startInfo.ArgumentList.Add("--working-directory");
                startInfo.ArgumentList.Add(projectPath);
                break;
            case "windows-terminal":
                startInfo.ArgumentList.Add("-d");
                startInfo.ArgumentList.Add(projectPath);
                break;
            default:
                throw new InvalidOperationException("Le terminal sélectionné n’est pas pris en charge.");
        }

        return startInfo;
    }

    private static bool StartProcess(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo);
        return process is not null;
    }

    private static bool IsExecutableAvailable(string path)
    {
        try
        {
            if (OperatingSystem.IsMacOS() && path.EndsWith(".app", StringComparison.Ordinal))
            {
                return Directory.Exists(path);
            }

            if (!File.Exists(path))
            {
                return false;
            }

            return OperatingSystem.IsWindows()
                || (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static IReadOnlyList<TerminalDefinition> GetDefinitions()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return
            [
                new(new("macos-terminal", "Terminal"), "/usr/bin/open", [
                    "/System/Applications/Utilities/Terminal.app",
                    "/Applications/Utilities/Terminal.app"
                ]),
                new(new("iterm2", "iTerm2"), "/usr/bin/open", [
                    "/Applications/iTerm.app",
                    Path.Combine(home, "Applications", "iTerm.app")
                ])
            ];
        }

        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return
            [
                new(new("windows-terminal", "Windows Terminal"),
                    Path.Combine(local, "Microsoft", "WindowsApps", "wt.exe"),
                    [Path.Combine(local, "Microsoft", "WindowsApps", "wt.exe")])
            ];
        }

        if (OperatingSystem.IsLinux())
        {
            return
            [
                new(new("gnome-terminal", "GNOME Terminal"), "/usr/bin/gnome-terminal", ["/usr/bin/gnome-terminal"]),
                new(new("konsole", "Konsole"), "/usr/bin/konsole", ["/usr/bin/konsole"]),
                new(new("xfce-terminal", "Xfce Terminal"), "/usr/bin/xfce4-terminal", ["/usr/bin/xfce4-terminal"])
            ];
        }

        return [];
    }

    private sealed record TerminalDefinition(
        ProjectTerminal Terminal,
        string Executable,
        IReadOnlyList<string> Paths);
}
