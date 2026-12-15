using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record ContainerServiceStatus(string Id, string Name, string Image, string State);
public sealed record ContainerServiceResult(bool Success, string Message);

public interface IContainerServiceLifecycle
{
    public Task<IReadOnlyList<ContainerServiceStatus>> ListAsync(CancellationToken cancellationToken = default);
    public string Describe(string service, string action);
    public Task<ContainerServiceResult> ExecuteAsync(string service, string action, bool dryRun, bool confirmed, bool allowNetwork, CancellationToken cancellationToken = default);
}

/// <summary>Local Docker lifecycle for Mailpit (no credentials) and for PostgreSQL/Redis (generated password kept in the native secret store).</summary>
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
    private ISecretStore? secretStore;
    private readonly string? secretRoot;
    private readonly TimeSpan readinessDelay;
    private const int ReadinessAttempts = 60;

    public ContainerServiceLifecycle(string instance = "default", IContainerServiceIdentityStore? identityStore = null, ISecretStore? secretStore = null) : this(new LocalDiagnosticCommandRunner(
        TimeSpan.FromMinutes(5),
        static (process, cancellationToken) => process.WaitForExitAsync(cancellationToken),
        ResolveVector,
        true), instance, identityStore, secretStore)
    {
    }

    public ContainerServiceLifecycle(ILocalDiagnosticCommandRunner runner, string instance = "default", IContainerServiceIdentityStore? identityStore = null, ISecretStore? secretStore = null)
        : this(runner, instance, identityStore, secretStore, null, TimeSpan.FromSeconds(1))
    {
    }

    internal ContainerServiceLifecycle(ILocalDiagnosticCommandRunner runner, string instance, IContainerServiceIdentityStore? identityStore,
        ISecretStore? secretStore, string? secretRoot, TimeSpan readinessDelay)
    {
        this.secretStore = secretStore;
        this.secretRoot = secretRoot;
        this.readinessDelay = readinessDelay;
        ArgumentNullException.ThrowIfNull(runner);
        if (!Regex.IsMatch(instance, @"\A[a-z0-9][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
        {
            throw new ArgumentException("Identifiant d'instance invalide.", nameof(instance));
        }

        this.runner = runner;
        this.instance = instance;
        this.identityStore = identityStore ?? new ContainerServiceIdentityStore();
    }

    private enum SecretKind { None, PostgresPasswordFile, RedisConfig }

    private sealed record ServiceSpec(
        string Id, string User, (string Path, string Options)[] Tmpfs, int[] Ports, SecretKind Secret,
        string SecretTarget, string[] Env, string[] Command, string StartMessage)
    {
        public string Image => LocalServiceCatalog.Find(Id)!.Image;
        public bool Authenticated => Secret != SecretKind.None;
    }

    private static readonly ServiceSpec[] Specs =
    [
        new("mailpit", "10001:10001", [("/tmp", TmpfsOptions)], [1025, 8025], SecretKind.None, "", [], [],
            "Service démarré : http://127.0.0.1:8025 ; SMTP 127.0.0.1:1025."),
        new("postgresql", "999:999",
            [("/tmp", TmpfsOptions),
             ("/var/run/postgresql", "rw,noexec,nosuid,nodev,size=1m,uid=999,gid=999,mode=0755"),
             ("/var/lib/postgresql", "rw,noexec,nosuid,nodev,size=512m,uid=999,gid=999,mode=0700")],
            [5432], SecretKind.PostgresPasswordFile, "/run/frameforge-secret",
            ["POSTGRES_PASSWORD_FILE=/run/frameforge-secret", "POSTGRES_INITDB_ARGS=--auth-local=scram-sha-256 --auth-host=scram-sha-256"], [],
            "PostgreSQL démarré sur 127.0.0.1:5432 (utilisateur postgres, authentification SCRAM, données éphémères en mémoire)."),
        new("redis", "999:999",
            [("/tmp", TmpfsOptions), ("/data", "rw,noexec,nosuid,nodev,size=64m,uid=999,gid=999,mode=0700")],
            [6379], SecretKind.RedisConfig, "/run/frameforge-redis.conf", [], ["redis-server", "/run/frameforge-redis.conf"],
            "Redis démarré sur 127.0.0.1:6379 (authentification requirepass, données éphémères en mémoire).")
    ];

    private static ServiceSpec Spec(string id) => Specs.First(s => s.Id == id);

    private string SecretKey(ServiceSpec spec, string identity) => $"frameforge.service.{spec.Id}.{identity}.{instance}";

    private ISecretStore Secrets() => secretStore ??= OperatingSystem.IsMacOS() ? new MacOSKeychainSecretStore()
        : OperatingSystem.IsWindows() ? new WindowsCredentialSecretStore()
        : OperatingSystem.IsLinux() ? new LinuxSecretServiceSecretStore()
        : throw new PlatformNotSupportedException("Aucun trousseau natif disponible.");

    public IReadOnlyList<ContainerServiceStatus> List() =>
        LocalServiceCatalog.List().Select(s => new ContainerServiceStatus(s.Id, s.Name, s.Image, "disponible")).ToArray();

    public async Task<IReadOnlyList<ContainerServiceStatus>> ListAsync(CancellationToken cancellationToken = default)
    {
        var result = new List<ContainerServiceStatus>();
        string? identity = null;
        string? global = null;
        try
        {
            identity = ReadIdentity();
            if (identity is null)
            {
                await RunAsync(["version", "--format", "{{.Server.Version}}"], cancellationToken);
                global = "absent : profil non initialisé";
            }
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            global = $"indisponible : {exception.Message}";
        }

        foreach (var service in List())
        {
            var state = global;
            if (state is null)
            {
                try
                {
                    var container = await FindOwnedAsync(identity!, Spec(service.Id), cancellationToken);
                    state = container is null ? "absent" : container.Running ? "actif" : "arrêté";
                }
                catch (Exception exception) when (IsExpected(exception))
                {
                    state = $"indisponible : {exception.Message}";
                }
            }

            result.Add(service with { State = state });
        }

        return result;
    }

    private static bool IsExpected(Exception exception) =>
        exception is InvalidOperationException or JsonException or KeyNotFoundException or IOException or UnauthorizedAccessException or PlatformNotSupportedException;

    public string Describe(string service, string action)
    {
        ValidateService(service);
        if (action is not ("up" or "down" or "logs"))
        {
            throw new ArgumentException("Action de service non autorisée.");
        }

        var spec = Spec(service);
        return (action, service) switch
        {
            ("up", "mailpit") => $"Docker local : image {spec.Image}, conteneur propre au profil ({instance}), ports 127.0.0.1:1025 et 127.0.0.1:8025, sans volume ; création éventuelle de l'identité locale et téléchargement réseau.",
            ("up", _) => $"Docker local : image {spec.Image}, conteneur propre au profil ({instance}), port 127.0.0.1:{spec.Ports[0]} uniquement, données éphémères en mémoire (aucun volume) ; mot de passe aléatoire enregistré dans le trousseau natif (clé frameforge.service.{service}.*), jamais affiché, transmis par un fichier temporaire 0600 monté en lecture seule puis supprimé ; un conteneur arrêté est recréé ; création éventuelle de l'identité locale et téléchargement réseau.",
            ("down", "mailpit") => $"Docker local : arrêt et suppression du conteneur appartenant au profil ({instance}), sans supprimer de volume.",
            ("down", _) => $"Docker local : arrêt et suppression du conteneur appartenant au profil ({instance}) et de son mot de passe dans le trousseau natif ; les données éphémères sont perdues.",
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

        var spec = Spec(service);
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

            var containerName = Name(identity, spec);
            if (action is "up" or "down")
            {
                await RemoveStrandedCreationAsync(identity, spec, cancellationToken);
            }

            var container = await FindOwnedAsync(identity, spec, cancellationToken);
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
                if (container is not null)
                {
                    if (container.Running)
                    {
                        await RunAsync(["container", "stop", "--time", "10", container.Id], cancellationToken);
                    }

                    await RunAsync(["container", "rm", container.Id], cancellationToken);
                }

                var note = spec.Authenticated ? await DeleteSecretAsync(spec, identity) : string.Empty;
                return container is null
                    ? new(true, "Service déjà absent ; aucun changement." + note)
                    : new(true, "Service arrêté et conteneur supprimé ; aucun volume supprimé." + note);
            }

            if (container is not null)
            {
                if (!spec.Authenticated)
                {
                    if (!container.Running)
                    {
                        await RunAsync(["container", "start", container.Id], cancellationToken);
                    }

                    return new(true, spec.StartMessage);
                }

                if (container.Running)
                {
                    return new(true, spec.StartMessage);
                }

                // Le fichier de secret n'existe plus : un conteneur arrêté ne peut pas redémarrer, il est recréé.
                await RunAsync(["container", "rm", container.Id], cancellationToken);
            }

            await RunAsync(["image", "pull", spec.Image], cancellationToken);
            var volumes = await RunAsync(["image", "inspect", "--format", "{{json .Config.Volumes}}", spec.Image], cancellationToken);
            using (var json = JsonDocument.Parse(volumes.StandardOutput))
            {
                var declared = json.RootElement.ValueKind == JsonValueKind.Object
                    ? json.RootElement.EnumerateObject().Select(p => p.Name).ToArray() : [];
                if ((json.RootElement.ValueKind != JsonValueKind.Null && json.RootElement.ValueKind != JsonValueKind.Object)
                    || declared.Any(volume => spec.Tmpfs.All(t => t.Path != volume)))
                {
                    throw new InvalidOperationException("Image avec volumes déclarés refusée.");
                }
            }

            return spec.Authenticated
                ? await CreateAuthenticatedAsync(spec, identity, containerName, cancellationToken)
                : await CreatePlainAsync(spec, identity, containerName, cancellationToken);
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            return new(false, exception.Message);
        }
    }

    private async Task<ContainerServiceResult> CreatePlainAsync(ServiceSpec spec, string identity, string containerName, CancellationToken cancellationToken)
    {
        await RunCreateAsync(spec, identity, containerName, null, cancellationToken);
        var created = await FindOwnedAsync(identity, spec, cancellationToken);
        if (created is null || !created.Running)
        {
            throw new InvalidOperationException("Le conteneur créé n'a pas pu être vérifié comme actif.");
        }

        return new(true, spec.StartMessage);
    }

    private async Task RunCreateAsync(ServiceSpec spec, string identity, string containerName, string? secretSource, CancellationToken cancellationToken)
    {
        try
        {
            await RunAsync(BuildRunArgs(spec, containerName, identity, secretSource), cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // Typiquement un port déjà occupé : Docker laisse alors un conteneur « created » inutilisable.
            await RemoveStrandedCreationAsync(identity, spec, CancellationToken.None);
            throw;
        }
    }

    private async Task<ContainerServiceResult> CreateAuthenticatedAsync(ServiceSpec spec, string identity, string containerName, CancellationToken cancellationToken)
    {
        var password = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var isPostgres = spec.Secret == SecretKind.PostgresPasswordFile;
        var content = isPostgres ? password : $"requirepass {password}\nsave \"\"\nappendonly no\n";
        var store = Secrets();
        await store.SetAsync(SecretKey(spec, identity), password, cancellationToken);
        ContainerServiceSecretStaging? staging = null;
        try
        {
            staging = ContainerServiceSecretStaging.Create(secretRoot, isPostgres ? "secret" : "redis.conf", content);
            await RunCreateAsync(spec, identity, containerName, staging.FilePath, cancellationToken);
            var created = await FindOwnedAsync(identity, spec, cancellationToken);
            if (created is null || !created.Running)
            {
                throw new InvalidOperationException("Le conteneur créé n'a pas pu être vérifié comme actif.");
            }

            await WaitReadyAsync(spec, identity, created.Id, cancellationToken);
            await VerifyAuthenticationEnforcedAsync(spec, created.Id, cancellationToken);
            staging.Remove();
        }
        catch
        {
            await RemoveQuietlyAsync(spec, identity);
            try
            {
                await store.DeleteAsync(SecretKey(spec, identity), CancellationToken.None);
            }
            catch (Exception exception) when (IsExpected(exception))
            {
                // Le secret n'est associé à aucun conteneur ; l'échec principal est celui qui est signalé.
            }

            throw;
        }
        finally
        {
            staging?.TryRemove();
        }

        return new(true, spec.StartMessage + $" Mot de passe aléatoire dans le trousseau natif, clé {SecretKey(spec, identity)} ; il n'est jamais affiché.");
    }

    private async Task WaitReadyAsync(ServiceSpec spec, string identity, string id, CancellationToken cancellationToken)
    {
        string[] probe = spec.Secret == SecretKind.PostgresPasswordFile
            ? ["container", "exec", id, "pg_isready", "-h", "127.0.0.1", "-U", "postgres", "-q"]
            : ["container", "exec", id, "redis-cli", "-h", "127.0.0.1", "ping"];
        for (var attempt = 0; attempt < ReadinessAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await TryRunAsync(probe, cancellationToken);
            if (result.Started && result.ExitCode == 0)
            {
                if (spec.Secret == SecretKind.RedisConfig && !result.StandardOutput.Contains("NOAUTH", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Redis répond sans exiger d'authentification ; démarrage refusé.");
                }

                return;
            }

            var current = await FindOwnedAsync(identity, spec, cancellationToken);
            if (current is null || !current.Running)
            {
                throw new InvalidOperationException("Le conteneur s'est arrêté pendant l'initialisation (consultez les journaux avant de réessayer).");
            }

            await Task.Delay(readinessDelay, cancellationToken);
        }

        throw new InvalidOperationException("Le service n'est pas devenu prêt dans le délai imparti.");
    }

    private async Task VerifyAuthenticationEnforcedAsync(ServiceSpec spec, string id, CancellationToken cancellationToken)
    {
        if (spec.Secret != SecretKind.PostgresPasswordFile)
        {
            return;
        }

        var result = await TryRunAsync(["container", "exec", id, "psql", "-h", "127.0.0.1", "-U", "postgres", "-w", "-c", "SELECT 1"], cancellationToken);
        if (!result.Started || result.ExitCode == 0
            || !result.StandardError.Contains("no password supplied", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("L'authentification par mot de passe de PostgreSQL n'a pas pu être vérifiée ; démarrage refusé.");
        }
    }

    private async Task RemoveQuietlyAsync(ServiceSpec spec, string identity)
    {
        try
        {
            await RemoveStrandedCreationAsync(identity, spec, CancellationToken.None);
            var container = await FindOwnedAsync(identity, spec, CancellationToken.None);
            if (container is null)
            {
                return;
            }

            if (container.Running)
            {
                await RunAsync(["container", "stop", "--time", "10", container.Id], CancellationToken.None);
            }

            await RunAsync(["container", "rm", container.Id], CancellationToken.None);
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            // Nettoyage au mieux ; l'erreur d'origine reste celle qui est signalée.
        }
    }

    private async Task<string> DeleteSecretAsync(ServiceSpec spec, string identity)
    {
        try
        {
            await Secrets().DeleteAsync(SecretKey(spec, identity), CancellationToken.None);
            return " Mot de passe supprimé du trousseau natif.";
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            return $" Attention : le mot de passe n'a pas pu être supprimé du trousseau natif ({exception.Message}).";
        }
    }

    /// <summary>
    /// Supprime uniquement un conteneur de ce profil resté à l'état « created » (démarrage raté, par exemple port
    /// occupé) : filtré par nom exact, étiquette de propriétaire et état, il n'a jamais tourné ni écrit de données.
    /// </summary>
    private async Task RemoveStrandedCreationAsync(string identity, ServiceSpec spec, CancellationToken cancellationToken)
    {
        var list = await RunAsync(["container", "ls", "--all", "--no-trunc",
            "--filter", $"name=^/{Name(identity, spec)}$",
            "--filter", $"label={OwnerLabel}={OwnerPrefix}{identity}",
            "--filter", "status=created", "--format", "{{.ID}}"], cancellationToken);
        var ids = list.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (ids.Length == 1 && IsId(ids[0]))
        {
            await RunAsync(["container", "rm", ids[0]], cancellationToken);
        }
    }

    private static void ValidateService(string service)
    {
        if (LocalServiceCatalog.Find(service) is null || Specs.All(s => s.Id != service))
        {
            throw new ArgumentException("Service inconnu ou non autorisé.");
        }
    }

    private string? ReadIdentity()
    {
        var identity = identityStore.Read();
        return identity is null || ContainerServiceIdentityStore.IsValid(identity)
            ? identity
            : throw new InvalidOperationException("Identité locale de service invalide.");
    }

    private string Name(string identity, ServiceSpec spec) => $"frameforge-{identity}-{instance}-{spec.Id}";

    private static string[] BuildRunArgs(ServiceSpec spec, string name, string identity, string? secretSource)
    {
        var args = new List<string>
        {
            "container", "run", "--detach", "--pull", "never", "--name", name,
            "--label", $"{OwnerLabel}={OwnerPrefix}{identity}", "--label", $"{ServiceLabel}={spec.Id}",
            "--user", spec.User, "--read-only"
        };
        foreach (var (path, options) in spec.Tmpfs)
        {
            args.AddRange(["--tmpfs", $"{path}:{options}"]);
        }

        args.AddRange(["--security-opt", "no-new-privileges=true", "--cap-drop", "ALL", "--network", "bridge"]);
        if (spec.Authenticated)
        {
            args.AddRange(["--mount", $"type=bind,source={secretSource},target={spec.SecretTarget},readonly"]);
        }

        foreach (var env in spec.Env)
        {
            args.AddRange(["--env", env]);
        }

        foreach (var port in spec.Ports)
        {
            args.AddRange(["--publish", $"127.0.0.1:{port}:{port}/tcp"]);
        }

        args.Add(spec.Image);
        args.AddRange(spec.Command);
        return args.ToArray();
    }

    private async Task<OwnedContainer?> FindOwnedAsync(string identity, ServiceSpec spec, CancellationToken cancellationToken)
    {
        var containerName = Name(identity, spec);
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
            || config.GetProperty("Image").GetString() != spec.Image
            || labels.ValueKind != JsonValueKind.Object
            || !labels.TryGetProperty(OwnerLabel, out var owner) || owner.GetString() != OwnerPrefix + identity
            || !labels.TryGetProperty(ServiceLabel, out var service) || service.GetString() != spec.Id
            || config.GetProperty("User").GetString() != spec.User
            || host.GetProperty("NetworkMode").GetString() != "bridge"
            || networks.ValueKind != JsonValueKind.Object || networks.EnumerateObject().Count() != 1
            || !networks.TryGetProperty("bridge", out _)
            || !host.GetProperty("ReadonlyRootfs").GetBoolean()
            || host.GetProperty("Privileged").GetBoolean()
            || !IsEmpty(host.GetProperty("CapAdd"))
            || !HasOnly(host.GetProperty("CapDrop"), "ALL")
            || !HasOnly(host.GetProperty("SecurityOpt"), "no-new-privileges=true")
            || !HasTmpfs(host.GetProperty("Tmpfs"), spec)
            || !HasMounts(mounts, spec)
            || !HasEnvironmentAndCommand(config, spec)
            || bindings.ValueKind != JsonValueKind.Object || bindings.EnumerateObject().Count() != spec.Ports.Length
            || spec.Ports.Any(port => !HasBinding(bindings, $"{port}/tcp", port.ToString(System.Globalization.CultureInfo.InvariantCulture))))
        {
            throw new InvalidOperationException("Conteneur étranger ou configuration non conforme ; opération refusée.");
        }

        return new(ids[0], item.GetProperty("State").GetProperty("Running").GetBoolean());
    }

    private static bool HasMounts(JsonElement mounts, ServiceSpec spec)
    {
        if (mounts.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        if (!spec.Authenticated)
        {
            return mounts.GetArrayLength() == 0;
        }

        return mounts.GetArrayLength() == 1
            && mounts[0].TryGetProperty("Type", out var type) && type.GetString() == "bind"
            && mounts[0].TryGetProperty("Destination", out var destination) && destination.GetString() == spec.SecretTarget
            && mounts[0].TryGetProperty("RW", out var rw) && rw.ValueKind == JsonValueKind.False
            && mounts[0].TryGetProperty("Source", out var source) && source.GetString() is { } path
            && ContainerServiceSecretStaging.IsAcceptableSource(path);
    }

    private static bool HasEnvironmentAndCommand(JsonElement config, ServiceSpec spec)
    {
        var env = config.TryGetProperty("Env", out var e) && e.ValueKind == JsonValueKind.Array
            ? e.EnumerateArray().Select(v => v.GetString() ?? "").ToArray() : [];
        if (env.Any(v => v.StartsWith("POSTGRES_PASSWORD=", StringComparison.Ordinal)
                || v.StartsWith("REDIS_PASSWORD=", StringComparison.Ordinal))
            || spec.Env.Any(expected => !env.Contains(expected)))
        {
            return false;
        }

        if (spec.Command.Length == 0)
        {
            return true;
        }

        return config.TryGetProperty("Cmd", out var cmd) && cmd.ValueKind == JsonValueKind.Array
            && cmd.EnumerateArray().Select(v => v.GetString()).SequenceEqual(spec.Command);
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

    private static bool HasTmpfs(JsonElement tmpfs, ServiceSpec spec) =>
        tmpfs.ValueKind == JsonValueKind.Object && tmpfs.EnumerateObject().Count() == spec.Tmpfs.Length
        && spec.Tmpfs.All(t => tmpfs.TryGetProperty(t.Path, out var options) && options.GetString() == t.Options);

    private async Task<DiagnosticCommandResult> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        var result = await TryRunAsync(args, cancellationToken);
        if (!result.Started || result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Docker local indisponible ou commande échouée : {result.GetFailureDetails("aucun détail fourni")}");
        }

        return result;
    }

    private async Task<DiagnosticCommandResult> TryRunAsync(string[] args, CancellationToken cancellationToken)
    {
        var vector = new[] { "--host", Socket }.Concat(args).ToArray();
        var result = await runner.RunAsync("docker", vector, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static bool IsId(string value) =>
        Regex.IsMatch(value, @"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    internal static ProcessCommand ResolveVector(string executable, IReadOnlyList<string> args)
    {
        var valid = executable == "docker" && args.Count >= 4 && args[0] == "--host" && args[1] == Socket;
        var tail = args.Skip(2).ToArray();
        valid &= tail.SequenceEqual(["version", "--format", "{{.Server.Version}}"])
            || (tail.Length == 3 && tail[0] == "image" && tail[1] == "pull" && Specs.Any(s => s.Image == tail[2]))
            || (tail.Length == 5 && tail[0] == "image" && tail[1] == "inspect" && tail[2] == "--format"
                && tail[3] == "{{json .Config.Volumes}}" && Specs.Any(s => s.Image == tail[4]))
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
            || IsExecVector(tail)
            || IsRunVector(tail);
        if (!valid)
        {
            throw new ArgumentException("Vecteur Docker non autorisé.");
        }

        return new ProcessCommand(executable, Array.AsReadOnly(args.ToArray()));
    }

    private static bool IsExecVector(string[] tail) =>
        tail.Length >= 4 && tail[0] == "container" && tail[1] == "exec" && IsId(tail[2])
        && (tail.Skip(3).SequenceEqual(["pg_isready", "-h", "127.0.0.1", "-U", "postgres", "-q"])
            || tail.Skip(3).SequenceEqual(["psql", "-h", "127.0.0.1", "-U", "postgres", "-w", "-c", "SELECT 1"])
            || tail.Skip(3).SequenceEqual(["redis-cli", "-h", "127.0.0.1", "ping"]));

    private static bool IsNameFilter(string value) =>
        Regex.IsMatch(value, @"\Aname=\^/frameforge-[0-9a-f]{32}-[a-z0-9][a-z0-9-]{0,31}-(mailpit|postgresql|redis)\$\z",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static bool IsRunVector(string[] args)
    {
        if (args.Length < 8 || args[0] != "container" || args[1] != "run" || !IsNameFilter($"name=^/{args[6]}$"))
        {
            return false;
        }

        var spec = Specs.First(s => args[6].EndsWith("-" + s.Id, StringComparison.Ordinal));
        string? source = null;
        if (spec.Authenticated)
        {
            var index = Array.IndexOf(args, "--mount");
            var prefix = "type=bind,source=";
            var suffix = $",target={spec.SecretTarget},readonly";
            if (index < 0 || index + 1 >= args.Length || !args[index + 1].StartsWith(prefix, StringComparison.Ordinal)
                || !args[index + 1].EndsWith(suffix, StringComparison.Ordinal))
            {
                return false;
            }

            source = args[index + 1][prefix.Length..^suffix.Length];
            if (!ContainerServiceSecretStaging.IsAcceptableSource(source))
            {
                return false;
            }
        }

        return args.SequenceEqual(BuildRunArgs(spec, args[6], args[6].Substring(11, 32), source));
    }

    private sealed record OwnedContainer(string Id, bool Running);
}
