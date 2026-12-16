using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record ProcessCommand(string Executable, IReadOnlyList<string> Arguments);

public static class ProcessCommandResolver
{
    /// <summary>Outils dont seule la sonde `--version` (lecture seule) est autorisée.</summary>
    internal static readonly IReadOnlySet<string> VersionProbeTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "yarn", "pnpm", "corepack", "bun", "deno", "volta", "brew", "winget", "pip", "pip3", "cargo", "php", "composer", "ruby", "java"
    };

    private const int MaximumArgumentCount = 128;
    private const int MaximumArgumentLength = 4096;

    public static ProcessCommand Resolve(string executable, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentNullException.ThrowIfNull(arguments);
        ValidateCommand(executable, arguments);

        if (OperatingSystem.IsWindows()
            && string.Equals(executable, "npm", StringComparison.Ordinal))
        {
            var searchDirectories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            return ResolveWindowsNpm(searchDirectories, arguments);
        }

        if (OperatingSystem.IsWindows() && VersionProbeTools.Contains(executable))
        {
            // yarn, pnpm et corepack sont des shims .cmd sous Windows : on les localise sur le PATH.
            // Les arguments sont limités à la sonde fixe `--version`, donc sans risque d'injection.
            var found = ResolveWindowsShim(
                executable,
                (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
            return new ProcessCommand(found ?? executable, Array.AsReadOnly(arguments.ToArray()));
        }

        return ResolveInstalledRuntime(new ProcessCommand(executable, Array.AsReadOnly(arguments.ToArray())));
    }

    internal static string? ResolveWindowsShim(string executable, IEnumerable<string> searchDirectories)
    {
        var directories = searchDirectories.Where(Path.IsPathFullyQualified)
            .Select(TryGetFullPath).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var extension in new[] { ".exe", ".cmd", ".bat" })
        {
            var candidate = directories.Select(directory => Path.Combine(directory, executable + extension))
                .FirstOrDefault(File.Exists);
            if (candidate is not null)
            {
                return candidate;
            }
        }

        return null;
    }

    public static ProcessCommand ResolveProjectScript(string script, string projectFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectFileName);
        if (!IsSafeProjectFileName(projectFileName))
        {
            throw new ArgumentException("Le nom de fichier projet est invalide.", nameof(projectFileName));
        }

        var arguments = script switch
        {
            "build" => new[] { "build", projectFileName, "--no-restore" },
            "test" => new[] { "test", projectFileName, "--no-restore" },
            "run" => new[] { "run", "--project", projectFileName, "--no-restore" },
            _ => throw new ArgumentException(
                "Script non pris en charge. Les scripts autorisés sont : build, test et run.",
                nameof(script))
        };
        return ResolveInstalledRuntime(new ProcessCommand("dotnet", Array.AsReadOnly(arguments)));
    }

    public static ProcessCommand ResolveViteProjectScript(string script)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        var arguments = script switch
        {
            "build" => new[] { "node_modules/vite/bin/vite.js", "build" },
            "run" => new[] { "node_modules/vite/bin/vite.js" },
            _ => throw new ArgumentException(
                "Script non pris en charge pour Vite. Les scripts autorisés sont : build et run.",
                nameof(script))
        };
        return ResolveInstalledRuntime(new ProcessCommand("node", Array.AsReadOnly(arguments)));
    }

    private static ProcessCommand ResolveInstalledRuntime(ProcessCommand command)
    {
        if (!OperatingSystem.IsMacOS()
            || (command.Executable is not ("dotnet" or "node" or "npm")
                && !VersionProbeTools.Contains(command.Executable)
                && command.Executable != "go"))
        {
            return command;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return ResolveMacRuntime(command,
            (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries),
            ["/opt/homebrew/bin", "/usr/local/bin", "/usr/local/share/dotnet",
                Path.Combine(home, ".dotnet"), Path.Combine(home, ".cargo", "bin"),
                Path.Combine(home, "Library", "pnpm"), Path.Combine(home, ".bun", "bin"),
                Path.Combine(home, ".deno", "bin"), "/usr/local/go/bin"]);
    }

    internal static ProcessCommand ResolveMacRuntime(
        ProcessCommand command, IEnumerable<string> searchDirectories, IEnumerable<string> installDirectories)
    {
        var search = searchDirectories.Where(Path.IsPathFullyQualified)
            .Select(TryGetFullPath).OfType<string>().ToArray();
        if (FindRuntime(command.Executable, search) is not null
            && (command.Executable != "npm" || FindRuntime("node", search) is not null))
        {
            return command;
        }

        var directories = search.Concat(installDirectories.Where(Path.IsPathFullyQualified)
                .Select(TryGetFullPath).OfType<string>())
            .Distinct(StringComparer.Ordinal).ToArray();
        if (command.Executable == "npm")
        {
            var node = FindRuntime("node", directories);
            var npmCli = directories.SelectMany(directory => new[]
                {
                    Path.Combine(directory, "node_modules", "npm", "bin", "npm-cli.js"),
                    Path.GetFullPath(Path.Combine(directory, "..", "lib", "node_modules", "npm", "bin", "npm-cli.js"))
                })
                .FirstOrDefault(File.Exists);
            if (node is not null && npmCli is not null)
            {
                // Avoid npm's env shebang when the GUI process cannot find node on PATH.
                return new ProcessCommand(node, Array.AsReadOnly(new[] { npmCli }.Concat(command.Arguments).ToArray()));
            }

            return command;
        }

        return FindRuntime(command.Executable, directories) is { } executable
            ? command with { Executable = executable }
            : command;
    }

    private static string? FindRuntime(string executable, IEnumerable<string> directories) =>
        directories.Select(directory => Path.Combine(directory, executable)).FirstOrDefault(File.Exists);

    public static ProcessCommand ResolveWindowsNpm(
        IEnumerable<string> searchDirectories,
        IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(searchDirectories);
        ArgumentNullException.ThrowIfNull(arguments);
        ValidateCommand("npm", arguments);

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

    private static void ValidateCommand(string executable, IReadOnlyList<string> arguments)
    {
        if (arguments.Count is 0 or > MaximumArgumentCount
            || arguments.Any(argument =>
                argument is null
                || argument.Length > MaximumArgumentLength
                || argument.Any(char.IsControl)))
        {
            throw new ArgumentException("La liste d'arguments est vide ou invalide.", nameof(arguments));
        }

        var allowed = executable switch
        {
            "dotnet" => IsAllowedDotnetCommand(arguments),
            "npm" => IsAllowedNpmCommand(arguments),
            "git" => arguments.SequenceEqual(["--version"])
                || arguments.SequenceEqual(["init"])
                || arguments.SequenceEqual(["init", "--template="])
                || IsReadOnlyProjectBranchCommand(arguments),
            "node" => arguments.SequenceEqual(["--version"]),
            "python" or "python3" => arguments.SequenceEqual(["--version"]),
            "docker" or "podman" => arguments.SequenceEqual(["--version"]),
            "go" => arguments.SequenceEqual(["version"]),
            _ when VersionProbeTools.Contains(executable) => arguments.SequenceEqual(["--version"]),
            "fnm" => arguments.SequenceEqual(["--version"])
                || arguments.SequenceEqual(["list"])
                || arguments.SequenceEqual(["current"]),
            "uv" => arguments.SequenceEqual(["--version"])
                || arguments.SequenceEqual(["python", "list", "--only-installed", "--no-python-downloads"]),
            "rustup" => arguments.SequenceEqual(["--version"])
                || arguments.SequenceEqual(["toolchain", "list"]),
            "secret-tool" => IsAllowedSecretToolCommand(arguments),
            _ => false
        };
        if (!allowed)
        {
            throw new ArgumentException(
                $"L'exécutable ou la commande n'est pas autorisé : {executable}.",
                nameof(executable));
        }
    }

    private static bool IsReadOnlyProjectBranchCommand(IReadOnlyList<string> arguments) =>
        arguments.Count == 4
        && arguments[0] == "-C"
        && Path.IsPathFullyQualified(arguments[1])
        && arguments.Skip(2).SequenceEqual(["branch", "--show-current"]);

    private static bool IsAllowedDotnetCommand(IReadOnlyList<string> arguments)
    {
        if (arguments.SequenceEqual(["--list-sdks"])
            || arguments.SequenceEqual(["new", "list", "avalonia"])
            || arguments.SequenceEqual(["new", "install", "Avalonia.Templates"]))
        {
            return true;
        }

        if (arguments.Count == 8
            && arguments[0] == "add"
            && arguments[1] == "package"
            && UserPackagePolicy.ValidateName(PackageEcosystem.NuGet, arguments[2]) is null
            && arguments[3] == "--version"
            && UserPackagePolicy.ValidateExactVersion(PackageEcosystem.NuGet, arguments[4]) is null
            && arguments[5] == "--no-restore"
            && arguments[6] == "--project"
            && IsSafeProjectFileName(arguments[7]))
        {
            return true;
        }

        if (arguments.Count < 2
            || arguments[0] != "new"
            || arguments[1] is not ("webapi" or "avalonia.app"))
        {
            return false;
        }

        var seenOptions = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 2; index < arguments.Count; index++)
        {
            var option = arguments[index];
            if (option == "--no-restore")
            {
                if (!seenOptions.Add(option))
                {
                    return false;
                }

                continue;
            }

            if (option == "--use-controllers")
            {
                if (arguments[1] != "webapi" || !seenOptions.Add(option))
                {
                    return false;
                }

                continue;
            }

            if (option is not ("--name" or "--output" or "--framework")
                || !seenOptions.Add(option)
                || index + 1 >= arguments.Count
                || string.IsNullOrWhiteSpace(arguments[index + 1])
                || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return false;
            }

            if (option == "--name" && !IsValidProjectName(arguments[index + 1]))
            {
                return false;
            }

            if (option == "--framework"
                && !Regex.IsMatch(
                    arguments[index + 1],
                    @"^net[0-9]+(?:\.[0-9]+)*$",
                    RegexOptions.CultureInvariant))
            {
                return false;
            }

            index++;
        }

        return seenOptions.Contains("--name")
            && seenOptions.Contains("--output")
            && seenOptions.Contains("--no-restore")
            && (arguments[1] != "webapi" || seenOptions.Contains("--framework"));
    }

    private static bool IsAllowedNpmCommand(IReadOnlyList<string> arguments)
    {
        if (arguments.SequenceEqual(["--version"]))
        {
            return true;
        }

        if (arguments.Count == 8
            && arguments[0] == "exec"
            && arguments[1] == "--yes"
            && arguments[2].StartsWith("--package=create-vite@", StringComparison.Ordinal)
            && IsValidPackageVersion(arguments[2]["--package=create-vite@".Length..])
            && arguments[3] == "--"
            && arguments[4] == "create-vite"
            && arguments[5] == "."
            && arguments[6] == "--template"
            && arguments[7] == "react-ts")
        {
            return true;
        }

        var developmentOffset = arguments.Count == 11 ? 1 : 0;
        if ((arguments.Count == 10 || arguments.Count == 11 && arguments[6] == "--save-dev")
            && arguments[0] == "install"
            && arguments[1] == "--prefix"
            && arguments[2] == "."
            && arguments[3] == "--workspaces=false"
            && arguments[4] == "--package-lock-only"
            && arguments[5] == "--save-exact"
            && arguments[6 + developmentOffset] == "--ignore-scripts"
            && arguments[7 + developmentOffset] == "--no-audit"
            && arguments[8 + developmentOffset] == "--no-fund")
        {
            var packageReference = arguments[9 + developmentOffset];
            var separator = packageReference.LastIndexOf('@');
            return separator > 0
                && UserPackagePolicy.ValidateName(PackageEcosystem.Npm, packageReference[..separator]) is null
                && UserPackagePolicy.ValidateExactVersion(PackageEcosystem.Npm, packageReference[(separator + 1)..]) is null;
        }

        return false;
    }

    private static bool IsAllowedSecretToolCommand(IReadOnlyList<string> arguments)
    {
        if (arguments.SequenceEqual(["--version"]))
        {
            return true;
        }

        if (arguments.Count == 6
            && arguments[0] == "store"
            && arguments[1] == "--label=FrameForge"
            && arguments[2] == "service"
            && arguments[3] == "com.frameforge.secrets"
            && arguments[4] == "account"
            && IsValidSecretKey(arguments[5]))
        {
            return true;
        }

        return arguments.Count == 5
            && arguments[0] is "lookup" or "clear"
            && arguments[1] == "service"
            && arguments[2] == "com.frameforge.secrets"
            && arguments[3] == "account"
            && IsValidSecretKey(arguments[4]);
    }

    private static bool IsValidSecretKey(string value) =>
        value.Length is > 0 and <= 240
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private static bool IsValidProjectName(string value) =>
        value.Length is > 0 and <= 64
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private static bool IsValidPackageId(string value) =>
        value.Length is > 0 and <= 100
        && char.IsAsciiLetterOrDigit(value[0])
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private static bool IsValidPackageVersion(string value) =>
        Regex.IsMatch(
            value,
            @"^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$",
            RegexOptions.CultureInvariant);

    private static bool IsSafeProjectFileName(string value) =>
        string.Equals(Path.GetFileName(value), value, StringComparison.Ordinal)
        && value.Length > ".csproj".Length
        && value.Length <= 255
        && !value.StartsWith("-", StringComparison.Ordinal)
        && value.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-' or ' ');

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
