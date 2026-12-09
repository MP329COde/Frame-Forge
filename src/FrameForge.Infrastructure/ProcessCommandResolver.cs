namespace FrameForge.Infrastructure;

public sealed record ProcessCommand(string Executable, IReadOnlyList<string> Arguments);

public static class ProcessCommandResolver
{
    public static ProcessCommand Resolve(string executable, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentNullException.ThrowIfNull(arguments);

        if (OperatingSystem.IsWindows()
            && string.Equals(executable, "npm", StringComparison.OrdinalIgnoreCase))
        {
            var searchDirectories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            return ResolveWindowsNpm(searchDirectories, arguments);
        }

        return new ProcessCommand(executable, Array.AsReadOnly(arguments.ToArray()));
    }

    public static ProcessCommand ResolveWindowsNpm(
        IEnumerable<string> searchDirectories,
        IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(searchDirectories);
        ArgumentNullException.ThrowIfNull(arguments);

        var directories = searchDirectories
            .Select(TryGetFullPath)
            .Where(directory => directory is not null)
            .Select(directory => directory!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var nodePath = directories
            .Select(directory => Path.Combine(directory, "node.exe"))
            .FirstOrDefault(File.Exists);
        if (nodePath is null)
        {
            throw new FileNotFoundException(
                "npm ne peut pas être lancé : node.exe est introuvable dans les dossiers du PATH.");
        }

        var npmCliPath = directories
            .SelectMany(GetNpmCliCandidates)
            .FirstOrDefault(File.Exists);
        if (npmCliPath is null)
        {
            throw new FileNotFoundException(
                "npm ne peut pas être lancé sans shell : npm-cli.js est introuvable à partir du PATH.");
        }

        var resolvedArguments = new string[arguments.Count + 1];
        resolvedArguments[0] = npmCliPath;
        for (var index = 0; index < arguments.Count; index++)
        {
            resolvedArguments[index + 1] = arguments[index];
        }

        return new ProcessCommand(nodePath, Array.AsReadOnly(resolvedArguments));
    }

    private static string? TryGetFullPath(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(directory);
        }
        catch (Exception exception) when (
            exception is ArgumentException
                or NotSupportedException
                or PathTooLongException)
        {
            return null;
        }
    }

    private static IEnumerable<string> GetNpmCliCandidates(string directory)
    {
        yield return Path.Combine(directory, "node_modules", "npm", "bin", "npm-cli.js");

        if (string.Equals(Path.GetFileName(directory), ".bin", StringComparison.OrdinalIgnoreCase)
            && Directory.GetParent(directory) is { } nodeModulesDirectory)
        {
            yield return Path.Combine(nodeModulesDirectory.FullName, "npm", "bin", "npm-cli.js");
        }
    }
}
