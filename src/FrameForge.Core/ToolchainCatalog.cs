using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FrameForge.Core;

/// <summary>Système d'exploitation ciblé par une méthode d'installation.</summary>
public enum ToolchainOs
{
    Macos,
    Windows,
    Linux
}

/// <summary>Catégorie de méthode : paquet officiel, gestionnaire de versions, installeur officiel ou guide manuel.</summary>
public enum ToolchainMethodCategory
{
    OfficialPackage,
    VersionManager,
    OfficialInstaller,
    Manual
}

/// <summary>Niveau de recommandation présenté à l'utilisateur.</summary>
public enum ToolchainMethodRank
{
    Recommended,
    Flexible,
    Manual
}

/// <summary>Droits d'administrateur requis par une méthode.</summary>
public enum ToolchainAdminLevel
{
    /// <summary>Aucun droit particulier.</summary>
    None,

    /// <summary>Le système peut demander lui-même une élévation (UAC, mot de passe).</summary>
    Prompted,

    /// <summary>Droits administrateur obligatoires : la méthode n'est jamais exécutée par FrameForge.</summary>
    Required
}

/// <summary>Genre d'étape déclaratif. Aucune étape n'accepte de script arbitraire fourni à l'exécution.</summary>
public enum ToolchainStepKind
{
    /// <summary>Exécutable + arguments constants.</summary>
    Exec,

    /// <summary>Texte de script constant passé à <c>bash -c</c>, sans aucune interpolation.</summary>
    Shell,

    /// <summary>Script téléchargé, empreinte SHA-256 vérifiée, puis lancé par un interpréteur.</summary>
    DownloadScript,

    /// <summary>Binaire téléchargé, empreinte SHA-256 vérifiée, puis lancé.</summary>
    DownloadBinary
}

/// <summary>Famille de l'outil dans la matrice.</summary>
public enum ToolchainToolKind
{
    Runtime,
    PackageManager,
    VersionManager,
    SystemPackageManager,
    Container
}

public sealed record ToolchainStep
{
    public required ToolchainStepKind Kind { get; init; }

    public required string Description { get; init; }

    public string? Executable { get; init; }

    public IReadOnlyList<string> Arguments { get; init; } = [];

    public string? Script { get; init; }

    public string? Url { get; init; }

    public string? Sha256 { get; init; }

    /// <summary>Interpréteur d'un script téléchargé : <c>bash</c> ou <c>powershell</c>.</summary>
    public string? Interpreter { get; init; }

    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    public IReadOnlyList<string> NetworkHosts { get; init; } = [];
}

public sealed record ToolchainProfileBlock
{
    public required string Explanation { get; init; }

    public required IReadOnlyList<string> Lines { get; init; }
}

public sealed record ToolchainMethod
{
    public required string Id { get; init; }

    public required string Label { get; init; }

    public required string Summary { get; init; }

    public required ToolchainMethodCategory Category { get; init; }

    public required ToolchainMethodRank Rank { get; init; }

    public required ToolchainOs Os { get; init; }

    public required ToolchainAdminLevel Admin { get; init; }

    public required bool Network { get; init; }

    public IReadOnlyList<string> Prerequisites { get; init; } = [];

    public required IReadOnlyList<string> Modifies { get; init; }

    public required int EstimatedMinutes { get; init; }

    public required string Uninstall { get; init; }

    public required string OfficialUrl { get; init; }

    public required string VerifiedOn { get; init; }

    /// <summary>Outil dont la présence prouve la réussite (par défaut l'outil lui-même).</summary>
    public string? VerifiesTool { get; init; }

    public bool NeedsNewTerminal { get; init; }

    /// <summary>Architectures concernées (<c>arm64</c>, <c>x64</c>) ; vide = toutes.</summary>
    public IReadOnlyList<string> Architectures { get; init; } = [];

    public IReadOnlyList<ToolchainStep> Steps { get; init; } = [];

    /// <summary>Commandes à copier pour une installation manuelle (jamais exécutées par FrameForge).</summary>
    public IReadOnlyList<string> ManualCommands { get; init; } = [];

    public ToolchainProfileBlock? Profile { get; init; }

    /// <summary>Vrai si FrameForge peut exécuter la méthode après confirmation.</summary>
    public bool IsAutomated => Steps.Count > 0;
}

public sealed record ToolchainTool
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required ToolchainToolKind Kind { get; init; }

    public required string Purpose { get; init; }

    /// <summary>Noms des contrôles du diagnostic local qui doivent tous être disponibles.</summary>
    public required IReadOnlyList<string> CheckNames { get; init; }

    public string? MinimumVersion { get; init; }

    public required string OfficialUrl { get; init; }

    public required IReadOnlyList<ToolchainMethod> Methods { get; init; }

    public IReadOnlyList<ToolchainMethod> MethodsFor(ToolchainOs os) =>
        Methods.Where(method => method.Os == os).ToArray();
}

public sealed class ToolchainCatalog
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly Regex IdPattern = new("^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex Sha256Pattern = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex DatePattern = new(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex VersionPattern = new(@"^\d+(?:\.\d+){0,2}$", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex EnvNamePattern = new("^[A-Z][A-Z0-9_]{0,63}$", RegexOptions.CultureInvariant, RegexTimeout);

    /// <summary>Exécutables que la matrice peut déclarer dans une étape <c>exec</c>.</summary>
    public static readonly IReadOnlySet<string> AllowedExecutables = new HashSet<string>(StringComparer.Ordinal)
    {
        "brew", "winget", "corepack"
    };

    /// <summary>Variables d'environnement qu'une étape peut fixer (valeurs constantes).</summary>
    public static readonly IReadOnlySet<string> AllowedEnvironmentNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "PROFILE", "UV_NO_MODIFY_PATH", "INSTALLER_NO_MODIFY_PATH", "DOTNET_CLI_TELEMETRY_OPTOUT"
    };

    /// <summary>Hôtes officiels autorisés pour les téléchargements épinglés.</summary>
    public static readonly IReadOnlySet<string> AllowedDownloadHosts = new HashSet<string>(StringComparer.Ordinal)
    {
        "raw.githubusercontent.com", "github.com", "static.rust-lang.org", "releases.astral.sh", "astral.sh",
        "builds.dotnet.microsoft.com", "dot.net"
    };

    private static readonly char[] ForbiddenArgumentCharacters = ['$', '`', ';', '|', '&', '<', '>', '\n', '\r', '\\', '"', '\''];

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false) }
    };

    private ToolchainCatalog(string verifiedOn, IReadOnlyList<ToolchainTool> tools)
    {
        VerifiedOn = verifiedOn;
        Tools = tools;
    }

    public string VerifiedOn { get; }

    public IReadOnlyList<ToolchainTool> Tools { get; }

    public ToolchainTool? FindTool(string id) =>
        Tools.FirstOrDefault(tool => string.Equals(tool.Id, id, StringComparison.Ordinal));

    public ToolchainMethod? FindMethod(string toolId, string methodId, ToolchainOs os) =>
        FindTool(toolId)?.Methods.FirstOrDefault(method =>
            method.Os == os && string.Equals(method.Id, methodId, StringComparison.Ordinal));

    public static ToolchainOs? CurrentOs() =>
        OperatingSystem.IsMacOS() ? ToolchainOs.Macos
        : OperatingSystem.IsWindows() ? ToolchainOs.Windows
        : OperatingSystem.IsLinux() ? ToolchainOs.Linux
        : null;

    public static ToolchainCatalog LoadEmbedded()
    {
        using var stream = typeof(ToolchainCatalog).Assembly
            .GetManifestResourceStream("FrameForge.Core.catalog.toolchains.toolchains.json")
            ?? throw new InvalidDataException("La matrice des outils est absente de l'assembly.");
        return Load(stream);
    }

    public static ToolchainCatalog Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        if (buffer.Length > 2_000_000)
        {
            throw new InvalidDataException("La matrice des outils dépasse la taille maximale.");
        }

        RawFile raw;
        try
        {
            raw = JsonSerializer.Deserialize<RawFile>(buffer.ToArray(), SerializerOptions)
                ?? throw new InvalidDataException("La matrice des outils est vide.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Matrice des outils invalide : {exception.Message}", exception);
        }

        if (raw.SchemaVersion != 1)
        {
            throw new InvalidDataException("Version de schéma de la matrice non prise en charge.");
        }

        Require(raw.VerifiedOn is not null && DatePattern.IsMatch(raw.VerifiedOn), "verifiedOn doit être une date AAAA-MM-JJ.");
        var tools = (raw.Tools ?? throw new InvalidDataException("tools est obligatoire.")).ToArray();
        Validate(tools);
        return new ToolchainCatalog(raw.VerifiedOn!, tools);
    }

    private static void Validate(IReadOnlyList<ToolchainTool> tools)
    {
        Require(tools.Count > 0, "La matrice ne contient aucun outil.");
        Require(tools.Select(tool => tool.Id).Distinct(StringComparer.Ordinal).Count() == tools.Count, "Identifiants d'outils dupliqués.");
        var ids = tools.Select(tool => tool.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var tool in tools)
        {
            Require(IdPattern.IsMatch(tool.Id), $"Identifiant d'outil invalide : {tool.Id}.");
            RequireText(tool.Name, $"{tool.Id} : name");
            RequireText(tool.Purpose, $"{tool.Id} : purpose");
            Require(tool.CheckNames is { Count: > 0 } && tool.CheckNames.All(name => !string.IsNullOrWhiteSpace(name)), $"{tool.Id} : checkNames requis.");
            Require(tool.MinimumVersion is null || VersionPattern.IsMatch(tool.MinimumVersion), $"{tool.Id} : minimumVersion invalide.");
            RequireHttps(tool.OfficialUrl, $"{tool.Id} : officialUrl");
            Require(tool.Methods.Select(m => (m.Os, m.Id)).Distinct().Count() == tool.Methods.Count, $"{tool.Id} : méthodes dupliquées.");
            foreach (var method in tool.Methods)
            {
                ValidateMethod(tool, method, ids);
            }
        }
    }

    private static void ValidateMethod(ToolchainTool tool, ToolchainMethod method, ISet<string> toolIds)
    {
        var where = $"{tool.Id}/{method.Id}";
        Require(IdPattern.IsMatch(method.Id), $"{where} : identifiant invalide.");
        RequireText(method.Label, $"{where} : label");
        RequireText(method.Summary, $"{where} : summary");
        RequireText(method.Uninstall, $"{where} : uninstall");
        Require(method.Modifies.Count > 0 && method.Modifies.All(item => !string.IsNullOrWhiteSpace(item)), $"{where} : modifies requis.");
        Require(method.EstimatedMinutes is > 0 and <= 120, $"{where} : estimatedMinutes hors limites.");
        RequireHttps(method.OfficialUrl, $"{where} : officialUrl");
        Require(DatePattern.IsMatch(method.VerifiedOn), $"{where} : verifiedOn invalide.");
        Require(method.Architectures.All(a => a is "arm64" or "x64"), $"{where} : architecture inconnue.");
        Require(method.Prerequisites.All(toolIds.Contains), $"{where} : prérequis inconnu.");
        Require(method.VerifiesTool is null || toolIds.Contains(method.VerifiesTool), $"{where} : verifiesTool inconnu.");

        if (method.Steps.Count == 0)
        {
            Require(method.ManualCommands.Count > 0 || method.Category == ToolchainMethodCategory.Manual,
                $"{where} : une méthode non automatisée doit fournir manualCommands.");
            Require(method.Rank == ToolchainMethodRank.Manual, $"{where} : une méthode non automatisée doit avoir le rang manual.");
            return;
        }

        Require(method.Admin != ToolchainAdminLevel.Required, $"{where} : une méthode exigeant les droits administrateur ne peut pas être automatisée.");
        Require(method.Rank != ToolchainMethodRank.Manual, $"{where} : une méthode automatisée ne peut pas avoir le rang manual.");
        Require(method.Category != ToolchainMethodCategory.Manual, $"{where} : catégorie manual incompatible avec des étapes.");
        Require(method.Network, $"{where} : une méthode automatisée déclare le réseau.");
        foreach (var step in method.Steps)
        {
            ValidateStep(where, step);
        }

        if (method.Profile is { } profile)
        {
            RequireText(profile.Explanation, $"{where} : profile.explanation");
            Require(profile.Lines.Count > 0 && profile.Lines.All(line => line.Length is > 0 and <= 300 && !line.Any(char.IsControl)),
                $"{where} : lignes de profil invalides.");
        }
    }

    private static void ValidateStep(string where, ToolchainStep step)
    {
        RequireText(step.Description, $"{where} : description d'étape");
        Require(step.Environment.Keys.All(name => EnvNamePattern.IsMatch(name) && AllowedEnvironmentNames.Contains(name)),
            $"{where} : variable d'environnement non autorisée.");
        Require(step.Environment.Values.All(value => value.Length <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or '.')),
            $"{where} : valeur d'environnement invalide.");
        Require(step.NetworkHosts.All(host => host.Contains('.') && host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')),
            $"{where} : hôte réseau invalide.");
        switch (step.Kind)
        {
            case ToolchainStepKind.Exec:
                Require(step.Executable is not null && AllowedExecutables.Contains(step.Executable), $"{where} : exécutable non autorisé.");
                Require(step.Arguments.Count > 0, $"{where} : arguments requis.");
                RequireSafeArguments(where, step.Arguments);
                Require(step.Script is null && step.Url is null && step.Sha256 is null && step.Interpreter is null, $"{where} : champs étrangers dans exec.");
                Require(step.NetworkHosts.Count > 0, $"{where} : exec déclare ses hôtes réseau.");
                break;
            case ToolchainStepKind.Shell:
                Require(!string.IsNullOrWhiteSpace(step.Script) && step.Script.Length <= 600, $"{where} : script constant requis.");
                Require(step.Arguments.Count == 0 && step.Executable is null && step.Url is null, $"{where} : shell n'accepte aucun argument.");
                Require(!Regex.IsMatch(step.Script!, @"\$[0-9@*#?!]|\$\(|`|\{\{", RegexOptions.CultureInvariant, RegexTimeout),
                    $"{where} : le script constant ne doit contenir aucun paramètre positionnel ni substitution de commande.");
                break;
            case ToolchainStepKind.DownloadScript:
            case ToolchainStepKind.DownloadBinary:
                RequireHttps(step.Url, $"{where} : url");
                var host = new Uri(step.Url!).Host;
                Require(AllowedDownloadHosts.Contains(host), $"{where} : hôte de téléchargement non officiel : {host}.");
                Require(step.Sha256 is not null && Sha256Pattern.IsMatch(step.Sha256), $"{where} : empreinte SHA-256 épinglée requise.");
                Require(step.NetworkHosts.Contains(host, StringComparer.Ordinal), $"{where} : l'hôte de téléchargement doit figurer dans networkHosts.");
                RequireSafeArguments(where, step.Arguments, allowEmpty: true);
                Require(step.Executable is null && step.Script is null, $"{where} : champs étrangers dans le téléchargement.");
                if (step.Kind == ToolchainStepKind.DownloadScript)
                {
                    Require(step.Interpreter is "bash" or "powershell", $"{where} : interpréteur non autorisé.");
                }
                else
                {
                    Require(step.Interpreter is null, $"{where} : interpréteur interdit pour un binaire.");
                }

                break;
            default:
                throw new InvalidDataException($"{where} : genre d'étape inconnu.");
        }
    }

    private static void RequireSafeArguments(string where, IReadOnlyList<string> arguments, bool allowEmpty = false)
    {
        Require(allowEmpty || arguments.Count > 0, $"{where} : arguments requis.");
        foreach (var argument in arguments)
        {
            Require(argument.Length is > 0 and <= 200 && argument.IndexOfAny(ForbiddenArgumentCharacters) < 0 && !argument.Any(char.IsControl) && !argument.Contains('{'),
                $"{where} : argument non constant ou dangereux : {argument}.");
        }
    }

    private static void RequireHttps(string? url, string label)
    {
        Require(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo),
            $"{label} doit être une URL HTTPS.");
    }

    private static void RequireText(string? value, string label) =>
        Require(!string.IsNullOrWhiteSpace(value) && value.Length <= 2000, $"{label} est obligatoire.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException($"Matrice des outils invalide : {message}");
        }
    }

    private sealed record RawFile
    {
        [JsonPropertyName("$schema")]
        public string? Schema { get; init; }

        public int SchemaVersion { get; init; }

        public string? VerifiedOn { get; init; }

        public List<ToolchainTool>? Tools { get; init; }
    }
}
