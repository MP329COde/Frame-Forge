using System.Text.Json;
using System.Text.RegularExpressions;

namespace FrameForge.Infrastructure;

public sealed record ContainerServiceStatus(string Id, string Name, string Image, string State);
public sealed record ContainerServiceResult(bool Success, string Message);

public interface IContainerServiceLifecycle
{
    public Task<IReadOnlyList<ContainerServiceStatus>> ListAsync(CancellationToken cancellationToken = default);
    public string Describe(string service, string action);
    public Task<ContainerServiceResult> ExecuteAsync(string service, string action, bool dryRun, bool confirmed, bool allowNetwork, CancellationToken cancellationToken = default);
}

/// <summary>Local Docker lifecycle for the validated, credential-free Mailpit service.</summary>
public sealed class ContainerServiceLifecycle : IContainerServiceLifecycle
{
    private const string OwnerLabel = "org.frameforge.owner";
    private const string ServiceLabel = "org.frameforge.service";
    private const string OwnerPrefix = "frameforge-local-v2:";
    private const string Socket = "unix:///var/run/docker.sock";
    private const string TmpfsOptions = "rw,noexec,nosuid,nodev,size=16m,mode=1777";
    private readonly ILocalDiagnosticCommandRunner runner;
    private readonly IContainerServiceIdentityStore identityStore;
    private readonly string instance;

    public ContainerServiceLifecycle(string instance = "default", IContainerServiceIdentityStore? identityStore = null) : this(new LocalDiagnosticCommandRunner(
        TimeSpan.FromMinutes(5),
        static (process, cancellationToken) => process.WaitForExitAsync(cancellationToken),
        ResolveVector,
        true), instance, identityStore)
    {
    }

    public ContainerServiceLifecycle(ILocalDiagnosticCommandRunner runner, string instance = "default", IContainerServiceIdentityStore? identityStore = null)
    {
        ArgumentNullException.ThrowIfNull(runner);
        if (!Regex.IsMatch(instance, @"\A[a-z0-9][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
        {
            throw new ArgumentException("Identifiant d'instance invalide.", nameof(instance));
        }

        this.runner = runner;
        this.instance = instance;
        this.identityStore = identityStore ?? new ContainerServiceIdentityStore();
    }

    public IReadOnlyList<ContainerServiceStatus> List() =>
        LocalServiceCatalog.List().Select(s => new ContainerServiceStatus(
            s.Id, s.Name, s.Image, s.Id == "mailpit" ? "disponible" : "bloqué : politique d'authentification et stockage des identifiants non vérifiés")).ToArray();

    public async Task<IReadOnlyList<ContainerServiceStatus>> ListAsync(CancellationToken cancellationToken = default)
    {
        string state;
        try
        {
            var identity = ReadIdentity();
            if (identity is null)
            {
                await RunAsync(["version", "--format", "{{.Server.Version}}"], cancellationToken);
                state = "absent : profil non initialisé";
            }
            else
            {
                var container = await FindOwnedAsync(identity, cancellationToken);
                state = container is null ? "absent" : container.Running ? "actif" : "arrêté";
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or JsonException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            state = $"indisponible : {exception.Message}";
        }

        return List().Select(s => s.Id == "mailpit" ? s with { State = state } : s).ToArray();
    }

    public string Describe(string service, string action)
    {
        ValidateService(service);
        if (action is not ("up" or "down" or "logs"))
        {
            throw new ArgumentException("Action de service non autorisée.");
        }

        return action switch
        {
            "up" => $"Docker local : image {Image}, conteneur propre au profil ({instance}), ports 127.0.0.1:1025 et 127.0.0.1:8025, sans volume ; création éventuelle de l'identité locale et téléchargement réseau.",
            "down" => $"Docker local : arrêt et suppression du conteneur appartenant au profil ({instance}), sans supprimer de volume.",
            _ => $"Docker local : journaux privés bornés du conteneur appartenant au profil ({instance})."
        };
    }

    public async Task<ContainerServiceResult> ExecuteAsync(
        string service, string action, bool dryRun, bool confirmed, bool allowNetwork,
        CancellationToken cancellationToken = default)
    {
        var plan = Describe(service, action);
        if (dryRun)
        {
            return new(true, $"Simulation : {plan} Aucune commande exécutée.");
        }

        if (action is "up" or "down" && !confirmed)
        {
            return new(false, "Confirmation explicite requise.");
        }

        if (action == "up" && !allowNetwork)
        {
            return new(false, "Le démarrage exige le consentement réseau --allow-network.");
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = action == "up" ? identityStore.Create() : ReadIdentity();
            if (identity is null)
            {
                return action == "down"
                    ? new(true, "Profil non initialisé ; aucun changement.")
                    : new(false, "Profil non initialisé ; aucun journal.");
            }

            if (!ContainerServiceIdentityStore.IsValid(identity))
            {
                throw new InvalidOperationException("Identité locale de service invalide.");
            }

            var containerName = Name(identity);
            if (action is "up" or "down")
            {
                await RemoveStrandedCreationAsync(identity, cancellationToken);
            }

            var container = await FindOwnedAsync(identity, cancellationToken);
            if (action == "logs")
            {
                if (container is null)
                {
                    return new(false, "Service absent.");
                }

                var logs = await RunAsync(["container", "logs", "--tail", "200", container.Id], cancellationToken);
                return new(true, logs.StandardOutput + logs.StandardError);
            }

            if (action == "down")
            {
                if (container is null)
                {
                    return new(true, "Service déjà absent ; aucun changement.");
                }

                if (container.Running)
                {
                    await RunAsync(["container", "stop", "--time", "10", container.Id], cancellationToken);
                }

                await RunAsync(["container", "rm", container.Id], cancellationToken);
                return new(true, "Service arrêté et conteneur supprimé ; aucun volume supprimé.");
            }

            if (container is not null)
            {
                if (!container.Running)
                {
                    await RunAsync(["container", "start", container.Id], cancellationToken);
                }

                return new(true, "Service démarré : http://127.0.0.1:8025 ; SMTP 127.0.0.1:1025.");
            }

            await RunAsync(["image", "pull", Image], cancellationToken);
            var volumes = await RunAsync(["image", "inspect", "--format", "{{json .Config.Volumes}}", Image], cancellationToken);
            using (var json = JsonDocument.Parse(volumes.StandardOutput))
            {
                if (json.RootElement.ValueKind != JsonValueKind.Null
                    && (json.RootElement.ValueKind != JsonValueKind.Object || json.RootElement.EnumerateObject().Any()))
                {
                    throw new InvalidOperationException("Image avec volumes déclarés refusée.");
                }
            }

            try
            {
                await RunAsync(["container", "run", "--detach", "--pull", "never", "--name", containerName,
                    "--label", $"{OwnerLabel}={OwnerPrefix}{identity}", "--label", $"{ServiceLabel}=mailpit",
                    "--user", "10001:10001", "--read-only", "--tmpfs", $"/tmp:{TmpfsOptions}",
                    "--security-opt", "no-new-privileges=true", "--cap-drop", "ALL", "--network", "bridge",
                    "--publish", "127.0.0.1:1025:1025/tcp", "--publish", "127.0.0.1:8025:8025/tcp", Image], cancellationToken);
            }
            catch (InvalidOperationException)
            {
                // Typiquement un port déjà occupé : Docker laisse alors un conteneur « created » inutilisable.
                await RemoveStrandedCreationAsync(identity, CancellationToken.None);
                throw;
            }

            var created = await FindOwnedAsync(identity, cancellationToken);
            if (created is null || !created.Running)
            {
                throw new InvalidOperationException("Le conteneur créé n'a pas pu être vérifié comme actif.");
            }

            return new(true, "Service démarré : http://127.0.0.1:8025 ; SMTP 127.0.0.1:1025.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or JsonException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            return new(false, exception.Message);
        }
    }

    /// <summary>
    /// Supprime uniquement un conteneur de ce profil resté à l'état « created » (démarrage raté, par exemple port
    /// occupé) : filtré par nom exact, étiquette de propriétaire et état, il n'a jamais tourné ni écrit de données.
    /// </summary>
    private async Task RemoveStrandedCreationAsync(string identity, CancellationToken cancellationToken)
    {
        var list = await RunAsync(["container", "ls", "--all", "--no-trunc",
            "--filter", $"name=^/{Name(identity)}$",
            "--filter", $"label={OwnerLabel}={OwnerPrefix}{identity}",
            "--filter", "status=created", "--format", "{{.ID}}"], cancellationToken);
        var ids = list.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (ids.Length == 1 && IsId(ids[0]))
        {
            await RunAsync(["container", "rm", ids[0]], cancellationToken);
        }
    }

    private static string Image => LocalServiceCatalog.Find("mailpit")!.Image;

    private static void ValidateService(string service)
    {
        if (LocalServiceCatalog.Find(service) is null)
        {
            throw new ArgumentException("Service inconnu ou non autorisé.");
        }

        if (service != "mailpit")
        {
            throw new InvalidOperationException($"{service} est bloqué : la politique d'authentification et le stockage natif des identifiants ne sont pas vérifiés.");
        }
    }

    private string? ReadIdentity()
    {
        var identity = identityStore.Read();
        return identity is null || ContainerServiceIdentityStore.IsValid(identity)
            ? identity
            : throw new InvalidOperationException("Identité locale de service invalide.");
    }

    private string Name(string identity) => $"frameforge-{identity}-{instance}-mailpit";

    private async Task<OwnedContainer?> FindOwnedAsync(string identity, CancellationToken cancellationToken)
    {
        var containerName = Name(identity);
        var list = await RunAsync(["container", "ls", "--all", "--no-trunc", "--filter",
            $"name=^/{containerName}$", "--format", "{{.ID}}"], cancellationToken);
        var ids = list.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (ids.Length == 0)
        {
            return null;
        }

        if (ids.Length != 1 || !IsId(ids[0]))
        {
            throw new InvalidOperationException("Inventaire de conteneur ambigu ; opération refusée.");
        }

        var inspection = await RunAsync(["container", "inspect", ids[0]], cancellationToken);
        using var document = JsonDocument.Parse(inspection.StandardOutput);
        var items = document.RootElement;
        if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() != 1)
        {
            throw new InvalidOperationException("Inspection de conteneur ambiguë ; opération refusée.");
        }

        var item = items[0];
        var config = item.GetProperty("Config");
        var labels = config.GetProperty("Labels");
        var mounts = item.GetProperty("Mounts");
        var host = item.GetProperty("HostConfig");
        var bindings = host.GetProperty("PortBindings");
        var networks = item.GetProperty("NetworkSettings").GetProperty("Networks");
        if (item.GetProperty("Id").GetString() != ids[0]
            || item.GetProperty("Name").GetString() != "/" + containerName
            || config.GetProperty("Image").GetString() != Image
            || labels.ValueKind != JsonValueKind.Object
            || !labels.TryGetProperty(OwnerLabel, out var owner) || owner.GetString() != OwnerPrefix + identity
            || !labels.TryGetProperty(ServiceLabel, out var service) || service.GetString() != "mailpit"
            || config.GetProperty("User").GetString() != "10001:10001"
            || host.GetProperty("NetworkMode").GetString() != "bridge"
            || networks.ValueKind != JsonValueKind.Object || networks.EnumerateObject().Count() != 1
            || !networks.TryGetProperty("bridge", out _)
            || !host.GetProperty("ReadonlyRootfs").GetBoolean()
            || host.GetProperty("Privileged").GetBoolean()
            || !IsEmpty(host.GetProperty("CapAdd"))
            || !HasOnly(host.GetProperty("CapDrop"), "ALL")
            || !HasOnly(host.GetProperty("SecurityOpt"), "no-new-privileges=true")
            || !HasTmpfs(host.GetProperty("Tmpfs"))
            || mounts.ValueKind != JsonValueKind.Array || mounts.GetArrayLength() != 0
            || bindings.ValueKind != JsonValueKind.Object || bindings.EnumerateObject().Count() != 2
            || !HasBinding(bindings, "1025/tcp", "1025") || !HasBinding(bindings, "8025/tcp", "8025"))
        {
            throw new InvalidOperationException("Conteneur étranger ou configuration non conforme ; opération refusée.");
        }

        return new(ids[0], item.GetProperty("State").GetProperty("Running").GetBoolean());
    }

    private static bool HasBinding(JsonElement bindings, string key, string port) =>
        bindings.TryGetProperty(key, out var entries)
        && entries.ValueKind == JsonValueKind.Array && entries.GetArrayLength() == 1
        && entries[0].GetProperty("HostIp").GetString() == "127.0.0.1"
        && entries[0].GetProperty("HostPort").GetString() == port;

    private static bool HasOnly(JsonElement array, string value) =>
        array.ValueKind == JsonValueKind.Array && array.GetArrayLength() == 1 && array[0].GetString() == value;

    private static bool IsEmpty(JsonElement array) => array.ValueKind == JsonValueKind.Null
        || (array.ValueKind == JsonValueKind.Array && array.GetArrayLength() == 0);

    private static bool HasTmpfs(JsonElement tmpfs) =>
        tmpfs.ValueKind == JsonValueKind.Object && tmpfs.EnumerateObject().Count() == 1
        && tmpfs.TryGetProperty("/tmp", out var options) && options.GetString() == TmpfsOptions;

    private async Task<DiagnosticCommandResult> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        var vector = new[] { "--host", Socket }.Concat(args).ToArray();
        var result = await runner.RunAsync("docker", vector, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.Started || result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Docker local indisponible ou commande échouée : {result.GetFailureDetails("aucun détail fourni")}");
        }

        return result;
    }

    private static bool IsId(string value) =>
        Regex.IsMatch(value, @"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static ProcessCommand ResolveVector(string executable, IReadOnlyList<string> args)
    {
        var valid = executable == "docker" && args.Count >= 4 && args[0] == "--host" && args[1] == Socket;
        var tail = args.Skip(2).ToArray();
        valid &= tail.SequenceEqual(["version", "--format", "{{.Server.Version}}"])
            || tail.SequenceEqual(["image", "pull", Image])
            || tail.SequenceEqual(["image", "inspect", "--format", "{{json .Config.Volumes}}", Image])
            || (tail.Length == 8 && tail[0] == "container" && tail[1] == "ls" && tail[2] == "--all"
                && tail[3] == "--no-trunc" && tail[4] == "--filter" && IsNameFilter(tail[5])
                && tail[6] == "--format" && tail[7] == "{{.ID}}")
            || (tail.Length == 12 && tail[0] == "container" && tail[1] == "ls" && tail[2] == "--all"
                && tail[3] == "--no-trunc" && tail[4] == "--filter" && IsNameFilter(tail[5])
                && tail[6] == "--filter" && tail[7] == $"label={OwnerLabel}={OwnerPrefix}{tail[5].Substring(18, 32)}"
                && tail[8] == "--filter" && tail[9] == "status=created"
                && tail[10] == "--format" && tail[11] == "{{.ID}}")
            || (tail.Length == 3 && tail[0] == "container" && tail[1] is "inspect" or "start" or "rm" && IsId(tail[2]))
            || (tail.Length == 5 && tail[0] == "container" && tail[1] == "stop" && tail[2] == "--time" && tail[3] == "10" && IsId(tail[4]))
            || (tail.Length == 5 && tail[0] == "container" && tail[1] == "logs" && tail[2] == "--tail" && tail[3] == "200" && IsId(tail[4]))
            || IsRunVector(tail);
        if (!valid)
        {
            throw new ArgumentException("Vecteur Docker non autorisé.");
        }

        return new ProcessCommand(executable, Array.AsReadOnly(args.ToArray()));
    }

    private static bool IsNameFilter(string value) =>
        Regex.IsMatch(value, @"\Aname=\^/frameforge-[0-9a-f]{32}-[a-z0-9][a-z0-9-]{0,31}-mailpit\$\z",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static bool IsRunVector(string[] args) =>
        args.Length == 27 && args[0] == "container" && args[1] == "run"
        && args[2] == "--detach" && args[3] == "--pull" && args[4] == "never"
        && args[5] == "--name" && IsNameFilter($"name=^/{args[6]}$")
        && args[7] == "--label" && args[8] == $"{OwnerLabel}={OwnerPrefix}{args[6].Substring(11, 32)}"
        && args[9] == "--label" && args[10] == $"{ServiceLabel}=mailpit"
        && args[11] == "--user" && args[12] == "10001:10001" && args[13] == "--read-only"
        && args[14] == "--tmpfs" && args[15] == $"/tmp:{TmpfsOptions}"
        && args[16] == "--security-opt" && args[17] == "no-new-privileges=true"
        && args[18] == "--cap-drop" && args[19] == "ALL" && args[20] == "--network" && args[21] == "bridge"
        && args[22] == "--publish" && args[23] == "127.0.0.1:1025:1025/tcp"
        && args[24] == "--publish" && args[25] == "127.0.0.1:8025:8025/tcp" && args[26] == Image;

    private sealed record OwnedContainer(string Id, bool Running);
}
