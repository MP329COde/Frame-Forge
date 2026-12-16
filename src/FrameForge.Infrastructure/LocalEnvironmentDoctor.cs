using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record LocalEnvironmentCheck(
    string Name,
    string Scope,
    bool Available,
    bool Required,
    string Details)
{
    public IReadOnlyList<string> DetectedVersions { get; init; } = Array.Empty<string>();
}

public sealed record LocalEnvironmentDiagnostic(IReadOnlyList<LocalEnvironmentCheck> Checks)
{
    public bool HasRequiredTools => Checks.All(check => !check.Required || check.Available);
}

public sealed record LocalEnvironmentFix(
    string Name,
    string Executable,
    IReadOnlyList<string> Arguments,
    bool RequiresNetwork,
    string Details);

public sealed record LocalEnvironmentFixPlan(
    IReadOnlyList<LocalEnvironmentFix> Fixes,
    IReadOnlyList<string> ManualActions);

public sealed record LocalEnvironmentFixResult(string Name, bool Succeeded, string Details);

public sealed record DiagnosticCommandResult(
    bool Started,
    int? ExitCode,
    string StandardOutput,
    string StandardError,
    string FailureDetails)
{
    public string GetFailureDetails(string fallback)
    {
        if (!string.IsNullOrWhiteSpace(FailureDetails))
        {
            return FailureDetails;
        }

        if (!string.IsNullOrWhiteSpace(StandardError))
        {
            return StandardError.Trim();
        }

        if (!string.IsNullOrWhiteSpace(StandardOutput))
        {
            return StandardOutput.Trim();
        }

        return fallback;
    }
}

public interface ILocalDiagnosticCommandRunner
{
    public Task<DiagnosticCommandResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}

public sealed class LocalEnvironmentDoctor
{
    private static readonly TimeSpan VersionPatternTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly Regex VersionPattern = new(
        @"(?<!\d)v?(\d+\.\d+(?:\.\d+)?(?:[-+][0-9A-Za-z.-]+|\.[A-Za-z][0-9A-Za-z.-]*|(?:a|b|rc)\d+)?)",
        RegexOptions.CultureInvariant,
        VersionPatternTimeout);
    private static readonly Regex RustupToolchainPattern = new(
        @"^[A-Za-z0-9._+-]{1,128}$",
        RegexOptions.CultureInvariant,
        VersionPatternTimeout);

    private static readonly (string Name, string Executable, string[] Arguments, string Scope)[] ExtraTools =
    [
        ("Yarn", "yarn", ["--version"], "Gestionnaire de paquets JavaScript"),
        ("pnpm", "pnpm", ["--version"], "Gestionnaire de paquets JavaScript"),
        ("Corepack", "corepack", ["--version"], "Gestionnaire de paquets JavaScript"),
        ("Bun", "bun", ["--version"], "Environnement JavaScript"),
        ("Deno", "deno", ["--version"], "Environnement JavaScript"),
        ("Volta", "volta", ["--version"], "Gestionnaire de versions JavaScript"),
        ("Homebrew", "brew", ["--version"], "Gestionnaire de paquets système"),
        ("winget", "winget", ["--version"], "Gestionnaire de paquets système"),
        ("pip", "pip", ["--version"], "Gestionnaire de paquets Python"),
        ("Cargo", "cargo", ["--version"], "Outil Rust"),
        ("Go", "go", ["version"], "Outil local"),
        ("PHP", "php", ["--version"], "Outil local"),
        ("Composer", "composer", ["--version"], "Gestionnaire de paquets PHP"),
        ("Ruby", "ruby", ["--version"], "Outil local"),
        ("Java", "java", ["--version"], "Outil local")
    ];

    private readonly ILocalDiagnosticCommandRunner commandRunner;
    private readonly Func<string?>? nvmDirectoryResolver;

    public LocalEnvironmentDoctor()
        : this(new LocalDiagnosticCommandRunner(), DefaultNvmDirectory)
    {
    }

    public LocalEnvironmentDoctor(ILocalDiagnosticCommandRunner commandRunner)
        : this(commandRunner, null)
    {
    }

    /// <summary>
    /// <paramref name="nvmDirectoryResolver"/> renvoie le dossier d'installation de nvm ; nvm étant une fonction
    /// shell et non un exécutable, il est inventorié en lecture seule, sans lancer de processus.
    /// </summary>
    public LocalEnvironmentDoctor(ILocalDiagnosticCommandRunner commandRunner, Func<string?>? nvmDirectoryResolver)
    {
        ArgumentNullException.ThrowIfNull(commandRunner);
        this.commandRunner = commandRunner;
        this.nvmDirectoryResolver = nvmDirectoryResolver;
    }

    private static string? DefaultNvmDirectory()
    {
        var configured = Environment.GetEnvironmentVariable("NVM_DIR");
        if (!string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured))
        {
            return configured;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return string.IsNullOrWhiteSpace(home) ? null : Path.Combine(home, ".nvm");
    }

    private LocalEnvironmentCheck? CheckNvm()
    {
        if (nvmDirectoryResolver is null)
        {
            return null;
        }

        const string scope = "Gestionnaire local";
        var directory = nvmDirectoryResolver();
        if (directory is null || !File.Exists(Path.Combine(directory, "nvm.sh")))
        {
            return new LocalEnvironmentCheck(
                "nvm",
                scope,
                false,
                false,
                "nvm n'est pas installé (aucun nvm.sh trouvé). FrameForge ne l'installe pas.");
        }

        try
        {
            var versionsDirectory = Path.Combine(directory, "versions", "node");
            var versions = Directory.Exists(versionsDirectory)
                ? Directory.EnumerateDirectories(versionsDirectory)
                    .Select(path => Path.GetFileName(path))
                    .Where(name => name.Length > 1 && name[0] == 'v' && VersionPattern.IsMatch(name))
                    .Select(name => VersionPattern.Match(name).Groups[1].Value)
                    .Distinct(StringComparer.Ordinal)
                    .OrderByDescending(name => Version.TryParse(name, out var parsed) ? parsed : new Version(0, 0))
                    .Take(12)
                    .ToArray()
                : [];
            return new LocalEnvironmentCheck(
                "nvm",
                scope,
                true,
                false,
                $"Détecté en lecture seule (fonction shell, aucun processus lancé) ; versions Node.js locales : {(versions.Length == 0 ? "aucune" : string.Join(", ", versions))}")
            {
                DetectedVersions = Array.AsReadOnly(versions)
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new LocalEnvironmentCheck("nvm", scope, true, false, $"nvm détecté mais liste illisible : {exception.Message}");
        }
    }

    public async Task<LocalEnvironmentDiagnostic> CheckAsync(CancellationToken cancellationToken = default)
    {
        var checks = new List<LocalEnvironmentCheck>();
        var dotnet = await commandRunner.RunAsync("dotnet", ["--list-sdks"], cancellationToken);
        var sdkVersions = dotnet.StandardOutput
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
            .Where(versionText => versionText is not null && VersionPattern.IsMatch(versionText))
            .ToArray();
        var sdkVersionTexts = sdkVersions
            .Select(versionText => VersionPattern.Match(versionText!).Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var hasDotnet10 = dotnet.ExitCode == 0
            && sdkVersionTexts.Any(versionText =>
                Version.TryParse(versionText.Split('-', '+')[0], out var version) && version.Major == 10);
        checks.Add(new LocalEnvironmentCheck(
            ".NET SDK 10",
            "Recettes ASP.NET Core et Avalonia",
            hasDotnet10,
            true,
            hasDotnet10
                ? $"Versions SDK installées : {string.Join(", ", sdkVersionTexts)}"
                : dotnet.ExitCode == 0 && sdkVersionTexts.Length == 0
                    ? "Sortie non reconnue : aucun SDK .NET local n’a pu être identifié."
                    : dotnet.GetFailureDetails("Aucun SDK .NET 10 détecté."))
        {
            DetectedVersions = Array.AsReadOnly(sdkVersionTexts)
        });

        if (dotnet.Started && dotnet.ExitCode == 0)
        {
            var avaloniaTemplates = await commandRunner.RunAsync(
                "dotnet",
                ["new", "list", "avalonia"],
                cancellationToken);
            var hasAvaloniaTemplate = avaloniaTemplates.ExitCode == 0
                && avaloniaTemplates.StandardOutput.Contains("avalonia.app", StringComparison.OrdinalIgnoreCase);
            checks.Add(new LocalEnvironmentCheck(
                "Modèle Avalonia",
                "Recette Avalonia",
                hasAvaloniaTemplate,
                true,
                hasAvaloniaTemplate
                    ? "Le modèle avalonia.app est installé."
                    : avaloniaTemplates.GetFailureDetails("Le modèle avalonia.app n'est pas installé.")));
        }
        else
        {
            checks.Add(new LocalEnvironmentCheck(
                "Modèle Avalonia",
                "Recette Avalonia",
                false,
                true,
                "Impossible à vérifier sans le SDK .NET."));
        }

        var node = await commandRunner.RunAsync("node", ["--version"], cancellationToken);
        checks.Add(new LocalEnvironmentCheck(
            "Node.js",
            "Recette React",
            TryGetVersion(node, out var nodeVersion),
            false,
            nodeVersion ?? GetUnsupportedToolDetails(node, "Node.js"))
        {
            DetectedVersions = nodeVersion is null ? Array.Empty<string>() : [nodeVersion]
        });

        var npm = await commandRunner.RunAsync("npm", ["--version"], cancellationToken);
        checks.Add(new LocalEnvironmentCheck(
            "npm",
            "Recette React",
            TryGetVersion(npm, out var npmVersion),
            false,
            npmVersion ?? GetUnsupportedToolDetails(npm, "npm"))
        {
            DetectedVersions = npmVersion is null ? Array.Empty<string>() : [npmVersion]
        });

        var python = await commandRunner.RunAsync("python3", ["--version"], cancellationToken);
        if (!TryGetVersion(python, out _))
        {
            python = await commandRunner.RunAsync("python", ["--version"], cancellationToken);
        }

        checks.Add(CreateVersionCheck("Python", "Outil local", python));

        var git = await commandRunner.RunAsync("git", ["--version"], cancellationToken);
        checks.Add(CreateVersionCheck("Git", "Outil local", git));

        var docker = await commandRunner.RunAsync("docker", ["--version"], cancellationToken);
        checks.Add(CreateVersionCheck("Docker", "Conteneurisation locale", docker));

        var podman = await commandRunner.RunAsync("podman", ["--version"], cancellationToken);
        checks.Add(CreateVersionCheck("Podman", "Conteneurisation locale", podman));

        foreach (var (name, executable, arguments, scope) in ExtraTools)
        {
            var result = await commandRunner.RunAsync(executable, arguments, cancellationToken);
            if (executable == "pip" && !TryGetVersion(result, out _))
            {
                result = await commandRunner.RunAsync("pip3", arguments, cancellationToken);
            }

            checks.Add(CreateVersionCheck(name, scope, result));
        }

        checks.Add(await CheckManagerAsync(
            "fnm",
            ["--version"],
            ["list"],
            "Versions Node.js locales",
            FormatFnmVersions,
            cancellationToken));
        if (CheckNvm() is { } nvmCheck)
        {
            checks.Add(nvmCheck);
        }

        checks.Add(await CheckManagerAsync(
            "uv",
            ["--version"],
            ["python", "list", "--only-installed", "--no-python-downloads"],
            "Interpréteurs Python visibles localement",
            FormatUvInterpreters,
            cancellationToken));
        checks.Add(await CheckManagerAsync(
            "rustup",
            ["--version"],
            ["toolchain", "list"],
            "Toolchains Rust installées",
            FormatRustupToolchains,
            cancellationToken));

        return new LocalEnvironmentDiagnostic(Array.AsReadOnly(checks.ToArray()));
    }

    private async Task<LocalEnvironmentCheck> CheckManagerAsync(
        string manager,
        IReadOnlyList<string> versionArguments,
        IReadOnlyList<string> inventoryArguments,
        string inventoryLabel,
        Func<string, string> formatInventory,
        CancellationToken cancellationToken)
    {
        var versionResult = await commandRunner.RunAsync(manager, versionArguments, cancellationToken);
        if (!TryGetVersion(versionResult, out var version))
        {
            return new LocalEnvironmentCheck(
                manager,
                "Gestionnaire local",
                false,
                false,
                GetUnsupportedToolDetails(versionResult, manager));
        }

        var inventoryResult = await commandRunner.RunAsync(manager, inventoryArguments, cancellationToken);
        var inventory = inventoryResult.Started && inventoryResult.ExitCode == 0
            ? formatInventory(inventoryResult.StandardOutput)
            : $"Liste locale indisponible : {inventoryResult.GetFailureDetails($"échec de {manager} (code {inventoryResult.ExitCode?.ToString() ?? "inconnu"}).")}";
        return new LocalEnvironmentCheck(
            manager,
            "Gestionnaire local",
            true,
            false,
            $"Version {version} ; {inventoryLabel} : {inventory}");
    }

    private static string FormatFnmVersions(string output)
    {
        var versions = output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line =>
            {
                var match = VersionPattern.Match(line);
                return match.Success
                    ? match.Groups[1].Value
                    : null;
            })
            .Where(version => version is not null)
            .Distinct(StringComparer.Ordinal)
            .Take(12)
            .ToArray();
        return versions.Length == 0
            ? string.IsNullOrWhiteSpace(output) ? "aucune" : "sortie non reconnue"
            : string.Join(", ", versions);
    }

    private static string FormatUvInterpreters(string output)
    {
        var versions = output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => VersionPattern.Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value.Split(['-', '+'])[0])
            .Distinct(StringComparer.Ordinal)
            .Take(12)
            .ToArray();
        return versions.Length == 0
            ? string.IsNullOrWhiteSpace(output) ? "aucun" : "sortie non reconnue"
            : string.Join(", ", versions);
    }

    private static string FormatRustupToolchains(string output)
    {
        if (string.Equals(output.Trim(), "no installed toolchains", StringComparison.OrdinalIgnoreCase))
        {
            return "aucune";
        }

        var toolchains = output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Take(12)
            .Select(line =>
            {
                var name = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
                if (!RustupToolchainPattern.IsMatch(name))
                {
                    return null;
                }

                var suffix = line[name.Length..].Trim();
                if (suffix.Length > 0
                    && suffix is not ("(active)" or "(default)" or "(active, default)" or "(default, active)"))
                {
                    return null;
                }

                var markers = new List<string>(2);
                if (suffix.Contains("active", StringComparison.Ordinal))
                {
                    markers.Add("active");
                }

                if (line.Contains("default", StringComparison.Ordinal))
                {
                    markers.Add("default");
                }

                return markers.Count == 0 ? name : $"{name} ({string.Join(", ", markers)})";
            })
            .Where(toolchain => toolchain is not null)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return toolchains.Length == 0
            ? string.IsNullOrWhiteSpace(output) ? "aucune" : "sortie non reconnue"
            : string.Join(", ", toolchains);
    }

    private static LocalEnvironmentCheck CreateVersionCheck(
        string name,
        string scope,
        DiagnosticCommandResult result)
    {
        var available = TryGetVersion(result, out var version);
        return new LocalEnvironmentCheck(
            name,
            scope,
            available,
            false,
            version ?? GetUnsupportedToolDetails(result, name))
        {
            DetectedVersions = version is null ? Array.Empty<string>() : [version]
        };
    }

    private static bool TryGetVersion(DiagnosticCommandResult result, out string? version)
    {
        version = null;
        if (!result.Started || result.ExitCode != 0)
        {
            return false;
        }

        var match = VersionPattern.Match(result.StandardOutput);
        if (!match.Success)
        {
            return false;
        }

        version = match.Groups[1].Value;
        return true;
    }

    private static string GetUnsupportedToolDetails(DiagnosticCommandResult result, string toolName)
    {
        if (!result.Started || result.ExitCode != 0)
        {
            return result.GetFailureDetails($"{toolName} est introuvable ou a échoué.");
        }

        return $"Sortie de version non reconnue pour {toolName} : {result.StandardOutput.Trim()}";
    }

    public LocalEnvironmentFixPlan CreateFixPlan(LocalEnvironmentDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        var fixes = new List<LocalEnvironmentFix>();
        var manualActions = new List<string>();
        var dotnetAvailable = diagnostic.Checks.Any(check =>
            check.Name == ".NET SDK 10" && check.Available);
        var avaloniaAvailable = diagnostic.Checks.Any(check =>
            check.Name == "Modèle Avalonia" && check.Available);

        if (!dotnetAvailable)
        {
            manualActions.Add(
                "Installez manuellement le SDK .NET 10 depuis https://dotnet.microsoft.com/download/dotnet/10.0.");
        }
        else if (!avaloniaAvailable)
        {
            fixes.Add(new LocalEnvironmentFix(
                "Modèle Avalonia",
                "dotnet",
                ["new", "install", "Avalonia.Templates"],
                true,
                "Installer le modèle de projet Avalonia déclaré par la recette."));
        }

        var nodeAvailable = diagnostic.Checks.Any(check => check.Name == "Node.js" && check.Available);
        var npmAvailable = diagnostic.Checks.Any(check => check.Name == "npm" && check.Available);
        if (!nodeAvailable || !npmAvailable)
        {
            manualActions.Add(
                "Installez Node.js depuis https://nodejs.org/ ; aucune installation système automatique n'est proposée.");
        }

        return new LocalEnvironmentFixPlan(
            Array.AsReadOnly(fixes.ToArray()),
            Array.AsReadOnly(manualActions.ToArray()));
    }

    public async Task<IReadOnlyList<LocalEnvironmentFixResult>> ApplyFixesAsync(
        LocalEnvironmentDiagnostic diagnostic,
        CancellationToken cancellationToken = default)
    {
        var plan = CreateFixPlan(diagnostic);
        var results = new List<LocalEnvironmentFixResult>(plan.Fixes.Count);
        foreach (var fix in plan.Fixes)
        {
            results.Add(await ExecuteFixAsync(fix, cancellationToken));
        }

        return Array.AsReadOnly(results.ToArray());
    }

    public Task<LocalEnvironmentFixResult> ApplyFixAsync(
        LocalEnvironmentDiagnostic diagnostic,
        LocalEnvironmentFix fix,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fix);
        var plan = CreateFixPlan(diagnostic);
        var canonicalFix = plan.Fixes.FirstOrDefault(declared =>
            string.Equals(declared.Name, fix.Name, StringComparison.Ordinal)
            && string.Equals(declared.Executable, fix.Executable, StringComparison.Ordinal)
            && fix.Arguments is not null
            && declared.Arguments.SequenceEqual(fix.Arguments, StringComparer.Ordinal)
            && declared.RequiresNetwork == fix.RequiresNetwork
            && string.Equals(declared.Details, fix.Details, StringComparison.Ordinal));

        if (canonicalFix is null)
        {
            throw new ArgumentException("La correction sélectionnée ne correspond pas au plan déclaré.", nameof(fix));
        }

        return ExecuteFixAsync(canonicalFix, cancellationToken);
    }

    private async Task<LocalEnvironmentFixResult> ExecuteFixAsync(
        LocalEnvironmentFix fix,
        CancellationToken cancellationToken)
    {
        var result = await commandRunner.RunAsync(fix.Executable, fix.Arguments, cancellationToken);
        var succeeded = result.Started && result.ExitCode == 0;
        return new LocalEnvironmentFixResult(
            fix.Name,
            succeeded,
            succeeded
                ? "La commande de correction s'est terminée correctement."
                : result.GetFailureDetails("La commande de correction a échoué."));
    }
}

internal sealed class LocalDiagnosticCommandRunner : ILocalDiagnosticCommandRunner
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(10);
    private const int MaximumOutputCharacters = 16_384;

    private readonly TimeSpan commandTimeout;
    private readonly Func<Process, CancellationToken, Task> waitForExitAsync;
    private readonly Func<string, IReadOnlyList<string>, ProcessCommand> resolveCommand;
    private readonly bool isRuntimeMutation;

    public LocalDiagnosticCommandRunner()
        : this(CommandTimeout)
    {
    }

    internal LocalDiagnosticCommandRunner(TimeSpan commandTimeout)
        : this(commandTimeout, static (process, cancellationToken) =>
            process.WaitForExitAsync(cancellationToken))
    {
    }

    internal LocalDiagnosticCommandRunner(
        TimeSpan commandTimeout,
        Func<Process, CancellationToken, Task> waitForExitAsync)
        : this(commandTimeout, waitForExitAsync, ProcessCommandResolver.Resolve, false)
    {
    }

    internal LocalDiagnosticCommandRunner(
        TimeSpan commandTimeout,
        Func<Process, CancellationToken, Task> waitForExitAsync,
        Func<string, IReadOnlyList<string>, ProcessCommand> resolveCommand,
        bool isRuntimeMutation)
    {
        if (commandTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(commandTimeout));
        }

        ArgumentNullException.ThrowIfNull(waitForExitAsync);
        ArgumentNullException.ThrowIfNull(resolveCommand);
        this.commandTimeout = commandTimeout;
        this.waitForExitAsync = waitForExitAsync;
        this.resolveCommand = resolveCommand;
        this.isRuntimeMutation = isRuntimeMutation;
    }

    public async Task<DiagnosticCommandResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ProcessCommand command;
        try
        {
            command = resolveCommand(executable, arguments);
        }
        catch (FileNotFoundException exception)
        {
            return new DiagnosticCommandResult(false, null, string.Empty, string.Empty, exception.Message);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = command.Executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        ChildProcessEnvironment.Apply(startInfo);
        startInfo.Environment["NO_COLOR"] = "1";
        if (executable == "rustup")
        {
            startInfo.Environment["RUSTUP_AUTO_INSTALL"] = "0";
        }

        if (isRuntimeMutation && executable == "fnm")
        {
            startInfo.Environment.Remove("FNM_COREPACK_ENABLED");
        }
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new DiagnosticCommandResult(
                    false,
                    null,
                    string.Empty,
                    string.Empty,
                    $"Impossible de démarrer {executable}.");
            }
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            return new DiagnosticCommandResult(
                false,
                null,
                string.Empty,
                string.Empty,
                $"Impossible de démarrer {executable} : exécutable introuvable ou non exécutable.");
        }

        using var timeoutSource = new CancellationTokenSource(commandTimeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);
        var outputTask = ReadBoundedAsync(process.StandardOutput, MaximumOutputCharacters, linkedSource.Token);
        var errorTask = ReadBoundedAsync(process.StandardError, MaximumOutputCharacters, linkedSource.Token);
        try
        {
            await waitForExitAsync(process, linkedSource.Token);
            await Task.WhenAll(outputTask, errorTask).WaitAsync(linkedSource.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StopProcess(process);
            await Task.WhenAll(outputTask, errorTask);
            if (isRuntimeMutation)
            {
                return new DiagnosticCommandResult(
                    false,
                    null,
                    outputTask.Result,
                    errorTask.Result,
                    "Opération interrompue.");
            }

            throw;
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested)
        {
            StopProcess(process);
            await Task.WhenAll(outputTask, errorTask);
            return new DiagnosticCommandResult(
                false,
                null,
                outputTask.Result,
                errorTask.Result,
                $"{executable} a dépassé le délai de {commandTimeout.TotalSeconds:0.###} secondes.");
        }

        return new DiagnosticCommandResult(
            true,
            process.ExitCode,
            await outputTask,
            await errorTask,
            string.Empty);
    }

    private static async Task<string> ReadBoundedAsync(
        StreamReader reader,
        int maximumCharacters,
        CancellationToken cancellationToken)
    {
        var output = new StringBuilder(Math.Min(maximumCharacters, 4096));
        var buffer = new char[4096];
        var truncated = false;
        try
        {
            int charactersRead;
            while ((charactersRead = await reader.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
            {
                var remaining = maximumCharacters - output.Length;
                if (remaining > 0)
                {
                    output.Append(buffer, 0, Math.Min(remaining, charactersRead));
                }

                if (charactersRead > remaining)
                {
                    truncated = true;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }

        if (truncated)
        {
            output.Append("\n[Sortie tronquée]");
        }

        return output.ToString();
    }

    private static void StopProcess(Process process)
    {
        if (!process.HasExited)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
        }
    }
}
