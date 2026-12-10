using System.Text.RegularExpressions;

namespace FrameForge.Infrastructure;

public enum RuntimeManager
{
    Fnm,
    Uv,
    Rustup
}

public enum RuntimeAction
{
    Install,
    Update,
    Uninstall
}

public sealed record RuntimeOperation(RuntimeManager Manager, RuntimeAction Action, string Version);

public sealed class LocalRuntimeManager
{
    private const string VersionExpression = @"(?:0|[1-9][0-9]{0,8})\.(?:0|[1-9][0-9]{0,8})\.(?:0|[1-9][0-9]{0,8})";
    private const string Targets = @"(?:aarch64-apple-darwin|x86_64-apple-darwin|aarch64-unknown-linux-gnu|x86_64-unknown-linux-gnu|x86_64-unknown-linux-musl|aarch64-unknown-linux-musl|x86_64-pc-windows-msvc|aarch64-pc-windows-msvc|i686-pc-windows-msvc)";
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private readonly ILocalDiagnosticCommandRunner inspector;
    private readonly ILocalDiagnosticCommandRunner executor;

    public LocalRuntimeManager()
        : this(
            new LocalDiagnosticCommandRunner(),
            new LocalDiagnosticCommandRunner(
                TimeSpan.FromMinutes(15),
                static (process, cancellationToken) => process.WaitForExitAsync(cancellationToken),
                ResolveMutationVector,
                true))
    {
    }

    public LocalRuntimeManager(ILocalDiagnosticCommandRunner inspector, ILocalDiagnosticCommandRunner executor)
    {
        ArgumentNullException.ThrowIfNull(inspector);
        ArgumentNullException.ThrowIfNull(executor);
        this.inspector = inspector;
        this.executor = executor;
    }

    public static ProcessCommand Resolve(RuntimeOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (operation.Version is null
            || !Enum.IsDefined(operation.Manager)
            || !Enum.IsDefined(operation.Action)
            || !Matches(operation.Version, operation.Manager == RuntimeManager.Rustup
                ? $@"\A{VersionExpression}-{Targets}\z"
                : $@"\A{VersionExpression}\z"))
        {
            throw new ArgumentException("Version exacte ou cible non valide.", nameof(operation));
        }

        if (operation.Manager == RuntimeManager.Uv && operation.Action == RuntimeAction.Uninstall)
        {
            throw new InvalidOperationException("La désinstallation uv est indisponible : l’état actif de l’interpréteur ne peut pas être établi.");
        }

        var executable = operation.Manager switch
        {
            RuntimeManager.Fnm => "fnm",
            RuntimeManager.Uv => "uv",
            RuntimeManager.Rustup => "rustup",
            _ => throw new ArgumentException("Gestionnaire non autorisé.", nameof(operation))
        };
        var verb = operation.Action == RuntimeAction.Uninstall ? "uninstall" : "install";
        string[] arguments = operation.Manager switch
        {
            RuntimeManager.Fnm => [verb, operation.Version],
            RuntimeManager.Uv => ["python", verb, operation.Version],
            RuntimeManager.Rustup when operation.Action == RuntimeAction.Uninstall => ["toolchain", verb, operation.Version],
            RuntimeManager.Rustup => ["toolchain", verb, operation.Version, "--no-self-update"],
            _ => throw new ArgumentException("Gestionnaire non autorisé.", nameof(operation))
        };
        return new ProcessCommand(executable, Array.AsReadOnly(arguments));
    }

    public async Task<DiagnosticCommandResult> ExecuteAsync(RuntimeOperation operation, CancellationToken cancellationToken = default)
    {
        var command = Resolve(operation);
        cancellationToken.ThrowIfCancellationRequested();
        if (operation.Action == RuntimeAction.Uninstall)
        {
            await EnsureRemovableAsync(operation, cancellationToken);
        }

        return await executor.RunAsync(command.Executable, command.Arguments, cancellationToken);
    }

    internal static ProcessCommand ResolveMutationVector(string executable, IReadOnlyList<string> arguments)
    {
        RuntimeManager manager;
        string action;
        string version;
        if (executable == "fnm" && arguments.Count == 2)
        {
            manager = RuntimeManager.Fnm;
            action = arguments[0];
            version = arguments[1];
        }
        else if (executable == "uv" && arguments.Count == 3 && arguments[0] == "python")
        {
            manager = RuntimeManager.Uv;
            action = arguments[1];
            version = arguments[2];
        }
        else if (executable == "rustup" && arguments.Count is 3 or 4 && arguments[0] == "toolchain")
        {
            manager = RuntimeManager.Rustup;
            action = arguments[1];
            version = arguments[2];
        }
        else
        {
            throw new ArgumentException("Vecteur de gestion non autorisé.");
        }

        var operation = new RuntimeOperation(manager, action switch
        {
            "install" => RuntimeAction.Install,
            "uninstall" => RuntimeAction.Uninstall,
            _ => throw new ArgumentException("Action non autorisée.")
        }, version);
        var command = Resolve(operation);
        if (!command.Arguments.SequenceEqual(arguments))
        {
            throw new ArgumentException("Vecteur de gestion non autorisé.");
        }

        return command;
    }

    private async Task EnsureRemovableAsync(RuntimeOperation operation, CancellationToken cancellationToken)
    {
        if (operation.Manager == RuntimeManager.Fnm)
        {
            var list = await InspectAsync("fnm", ["list"], cancellationToken);
            var current = await InspectAsync("fnm", ["current"], cancellationToken);
            var active = current.Trim();
            if (!(active is "system" or "none" || Matches(active, $@"\Av{VersionExpression}\z")))
            {
                throw new InvalidOperationException("Version fnm active non reconnue ; désinstallation refusée.");
            }

            if (active == $"v{operation.Version}")
            {
                throw new InvalidOperationException("Cette version fnm est active ; désinstallation refusée.");
            }

            var nodeVersion = (await InspectAsync("node", ["--version"], cancellationToken)).Trim();
            if (!Matches(nodeVersion, $@"\Av{VersionExpression}\z"))
            {
                throw new InvalidOperationException("Version Node.js active non reconnue ; désinstallation refusée.");
            }

            if (nodeVersion == $"v{operation.Version}")
            {
                throw new InvalidOperationException("Cette version Node.js est visible dans le PATH ; désinstallation refusée.");
            }

            var found = false;
            foreach (var line in list.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var match = Regex.Match(line, $@"\A\s*\*?\s*(?<version>v{VersionExpression}|system)(?:\s+(?<aliases>[A-Za-z0-9_.-]+(?:,\s*[A-Za-z0-9_.-]+)*))?\s*\z", RegexOptions.CultureInvariant, RegexTimeout);
                if (!match.Success)
                {
                    throw new InvalidOperationException("Inventaire fnm non reconnu ; désinstallation refusée.");
                }

                if (match.Groups["version"].Value == $"v{operation.Version}")
                {
                    if (found || match.Groups["aliases"].Success)
                    {
                        throw new InvalidOperationException("Version fnm avec alias ou entrée ambiguë ; désinstallation refusée.");
                    }

                    found = true;
                }
            }

            if (!found)
            {
                throw new InvalidOperationException("Version absente de l’inventaire fnm ; désinstallation refusée.");
            }

            return;
        }

        var toolchains = await InspectAsync("rustup", ["toolchain", "list"], cancellationToken);
        var matched = false;
        foreach (var line in toolchains.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var match = Regex.Match(line.Trim(), @"\A(?<name>[A-Za-z0-9._+-]{1,128})(?:\s+\((?<markers>active|default|active, default|default, active)\))?\z", RegexOptions.CultureInvariant, RegexTimeout);
            if (!match.Success)
            {
                throw new InvalidOperationException("Inventaire rustup non reconnu ; désinstallation refusée.");
            }

            if (match.Groups["name"].Value == operation.Version)
            {
                if (matched || match.Groups["markers"].Success)
                {
                    throw new InvalidOperationException("Toolchain active, par défaut ou ambiguë ; désinstallation refusée.");
                }

                matched = true;
            }
        }

        if (!matched)
        {
            throw new InvalidOperationException("Toolchain absente de l’inventaire rustup ; désinstallation refusée.");
        }
    }

    private async Task<string> InspectAsync(string executable, string[] arguments, CancellationToken cancellationToken)
    {
        var result = await inspector.RunAsync(executable, arguments, cancellationToken);
        if (!result.Started || result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Vérification {executable} impossible : {result.GetFailureDetails($"code {result.ExitCode?.ToString() ?? "inconnu"}")}");
        }

        if (result.StandardOutput.Contains("[Sortie tronquée]", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Inventaire {executable} tronqué ; désinstallation refusée.");
        }

        return result.StandardOutput;
    }

    private static bool Matches(string input, string pattern) =>
        Regex.IsMatch(input, pattern, RegexOptions.CultureInvariant, RegexTimeout);
}
