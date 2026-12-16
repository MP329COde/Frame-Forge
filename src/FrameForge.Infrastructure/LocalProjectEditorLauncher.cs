using System.ComponentModel;
using System.Diagnostics;

namespace FrameForge.Infrastructure;

public sealed record ProjectEditor(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed record ProjectEditorLaunchResult(bool Succeeded, string Message);

public sealed class LocalProjectEditorLauncher
{
    private readonly Func<string, bool> isAvailable;
    private readonly Func<ProcessStartInfo, bool> startProcess;

    public LocalProjectEditorLauncher()
        : this(IsExecutableAvailable, StartProcess)
    {
    }

    internal LocalProjectEditorLauncher(Func<string, bool> isAvailable, Func<ProcessStartInfo, bool> startProcess)
    {
        this.isAvailable = isAvailable;
        this.startProcess = startProcess;
    }

    public IReadOnlyList<ProjectEditor> GetAvailableEditors() =>
        Array.AsReadOnly(GetDefinitions()
            .Where(definition => definition.Paths.Any(IsCandidateAvailable))
            .Select(definition => definition.Editor)
            .ToArray());

    public ProjectEditorLaunchResult Open(string? editorId, string? projectPath)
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

            var definition = GetDefinitions().FirstOrDefault(candidate =>
                string.Equals(candidate.Editor.Id, editorId, StringComparison.Ordinal));
            if (definition is null)
            {
                return new(false, "Sélectionnez un éditeur pris en charge.");
            }

            var executable = definition.Paths.FirstOrDefault(IsCandidateAvailable);
            if (executable is null)
            {
                return new(false, $"L’éditeur « {definition.Editor.Name} » est introuvable ou indisponible.");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false
            };
            startInfo.ArgumentList.Add(projectPath);
            return startProcess(startInfo)
                ? new(true, $"Éditeur « {definition.Editor.Name} » lancé.")
                : new(false, $"Impossible de démarrer l’éditeur « {definition.Editor.Name} ».");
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
            return new(false, $"Impossible de lancer l’éditeur : {exception.Message}");
        }
    }

    private static bool StartProcess(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo);
        return process is not null;
    }

    private bool IsCandidateAvailable(string path) => Path.IsPathFullyQualified(path) && isAvailable(path);

    private static bool IsExecutableAvailable(string path)
    {
        try
        {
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

    private static IReadOnlyList<EditorDefinition> GetDefinitions()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            return
            [
                new(new("vscode", "Visual Studio Code"), [
                    "/Applications/Visual Studio Code.app/Contents/MacOS/Electron",
                    Path.Combine(home, "Applications/Visual Studio Code.app/Contents/MacOS/Electron")]),
                new(new("vscodium", "VSCodium"), [
                    "/Applications/VSCodium.app/Contents/MacOS/Electron",
                    Path.Combine(home, "Applications/VSCodium.app/Contents/MacOS/Electron")])
            ];
        }

        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return
            [
                new(new("vscode", "Visual Studio Code"), [
                    Path.Combine(local, "Programs", "Microsoft VS Code", "Code.exe"),
                    Path.Combine(programs, "Microsoft VS Code", "Code.exe")]),
                new(new("vscodium", "VSCodium"), [
                    Path.Combine(local, "Programs", "VSCodium", "VSCodium.exe"),
                    Path.Combine(programs, "VSCodium", "VSCodium.exe")])
            ];
        }

        if (OperatingSystem.IsLinux())
        {
            return
            [
                new(new("vscode", "Visual Studio Code"), ["/usr/share/code/code"]),
                new(new("vscodium", "VSCodium"), ["/usr/share/codium/codium", "/opt/vscodium/codium"])
            ];
        }

        return [];
    }

    private sealed record EditorDefinition(ProjectEditor Editor, IReadOnlyList<string> Paths);
}
