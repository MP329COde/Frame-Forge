using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record AiStatus(string ProviderId, string ProviderName, string Endpoint, string Model, bool Remote, bool Consented, bool HasKey);

public sealed record AiAuditEntry(DateTimeOffset Timestamp, string ProviderId, string Model, string Purpose, string SentText);

public sealed class AiNotConfiguredException() : InvalidOperationException("Aucune IA n'est configurée.");

public sealed class AiConsentRequiredException() : InvalidOperationException("Le consentement d'envoi à ce service distant est requis.");

/// <summary>Configuration, consent, key storage and audit trail for the optional AI feature. Off by default.</summary>
public sealed class AiService
{
    private const int MaxAuditBytes = 524_288;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ISecretStore secrets;
    private readonly HttpClient http;
    private readonly string directory;
    private readonly AiProviderCatalog catalog;

    public AiService(ISecretStore secrets, HttpClient http, string directory, AiProviderCatalog? catalog = null)
    {
        this.secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        this.http = http ?? throw new ArgumentNullException(nameof(http));
        this.directory = Path.GetFullPath(directory);
        this.catalog = catalog ?? AiProviderCatalog.LoadEmbedded();
    }

    public static AiService CreateDefault()
    {
        ISecretStore store = OperatingSystem.IsMacOS() ? new MacOSKeychainSecretStore()
            : OperatingSystem.IsWindows() ? new WindowsCredentialSecretStore()
            : OperatingSystem.IsLinux() ? new LinuxSecretServiceSecretStore()
            : throw new PlatformNotSupportedException("Aucun trousseau natif disponible.");
        return new AiService(store, AiHttpProvider.CreateHttpClient(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameForge"));
    }

    public AiProviderCatalog Catalog => catalog;

    private string ConfigPath => Path.Combine(directory, "ai.json");

    private string AuditPath => Path.Combine(directory, "ai-log.jsonl");

    /// <summary>Reads local state only; never touches the network.</summary>
    public async Task<AiStatus?> StatusAsync(CancellationToken cancellationToken = default, bool includeKey = true)
    {
        var config = await LoadAsync(cancellationToken);
        if (config is null)
        {
            return null;
        }

        var definition = catalog.FindById(config.ProviderId) ?? throw new InvalidDataException("Fournisseur d'IA inconnu.");
        var endpoint = AiProviderCatalog.ValidateEndpoint(definition, config.Endpoint);
        var hasKey = config.HasKey && (!includeKey || await secrets.GetAsync(SecretId(definition.Id), cancellationToken) is not null);
        return new AiStatus(definition.Id, definition.Name, endpoint.AbsoluteUri, config.Model,
            AiProviderCatalog.IsRemote(endpoint), config.Consented, hasKey);
    }

    public async Task ConnectAsync(
        string providerId, string? endpoint, string model, string? key, bool consent, CancellationToken cancellationToken = default)
    {
        var definition = catalog.FindById(providerId) ?? throw new ArgumentException("Fournisseur d'IA inconnu.");
        var uri = AiProviderCatalog.ValidateEndpoint(definition, endpoint);
        if (string.IsNullOrWhiteSpace(model) || model.Length > 200 || model.Any(char.IsControl))
        {
            throw new ArgumentException("Nom de modèle invalide.");
        }

        if (definition.RequiresKey && string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Une clé d'API est obligatoire pour ce fournisseur.");
        }

        if (key is not null && (key.Length > 1024 || key.Any(char.IsControl)))
        {
            throw new ArgumentException("Clé d'API invalide.");
        }

        if (AiProviderCatalog.IsRemote(uri) && !consent)
        {
            throw new AiConsentRequiredException();
        }

        var previous = await LoadAsync(cancellationToken);
        var hasKey = !string.IsNullOrWhiteSpace(key);
        if (hasKey)
        {
            await secrets.SetAsync(SecretId(definition.Id), key!, cancellationToken);
        }

        if (previous is not null && previous.ProviderId != definition.Id)
        {
            await secrets.DeleteAsync(SecretId(previous.ProviderId), cancellationToken);
        }

        await SaveAsync(new AiConfig(definition.Id, uri.AbsoluteUri, model.Trim(), AiProviderCatalog.IsRemote(uri) && consent, hasKey), cancellationToken);
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        var config = await LoadAsync(cancellationToken);
        if (config is not null)
        {
            await secrets.DeleteAsync(SecretId(config.ProviderId), cancellationToken);
        }

        if (File.Exists(ConfigPath))
        {
            File.Delete(ConfigPath);
        }
    }

    public async Task<string> TestAsync(CancellationToken cancellationToken = default)
    {
        var request = new AiRequest("Réponds uniquement par le mot : ok", "Test de connexion FrameForge.");
        return await SendAsync(request, "test", cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var (provider, _, _) = await BuildProviderAsync(cancellationToken);
        return await provider.ListModelsAsync(cancellationToken);
    }

    public async Task<AiSuggestion> RefineAsync(
        string description, FrameworkCatalog frameworks, ModuleCatalog modules, CancellationToken cancellationToken = default)
    {
        var request = AiPromptBuilder.Build(description, frameworks, modules);
        var raw = await SendAsync(request, "describe", cancellationToken);
        return AiSuggestionParser.Parse(raw, frameworks, modules);
    }

    /// <summary>Exactly what <see cref="RefineAsync"/> would send, for display before consent.</summary>
    public static AiRequest Preview(string description, FrameworkCatalog frameworks, ModuleCatalog modules) =>
        AiPromptBuilder.Build(description, frameworks, modules);

    public async Task<IReadOnlyList<AiAuditEntry>> ReadAuditAsync(int max = 20, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(AuditPath))
        {
            return [];
        }

        var lines = await File.ReadAllLinesAsync(AuditPath, cancellationToken);
        return lines.TakeLast(max)
            .Select(line => JsonSerializer.Deserialize<AiAuditEntry>(line, Json))
            .OfType<AiAuditEntry>().ToArray();
    }

    private async Task<string> SendAsync(AiRequest request, string purpose, CancellationToken cancellationToken)
    {
        var (provider, config, remote) = await BuildProviderAsync(cancellationToken);
        if (remote && !config.Consented)
        {
            throw new AiConsentRequiredException();
        }

        await AppendAuditAsync(new AiAuditEntry(DateTimeOffset.UtcNow, config.ProviderId, config.Model, purpose,
            request.SystemPrompt + "\n\n" + request.UserText), cancellationToken);
        return await provider.CompleteAsync(request, cancellationToken);
    }

    private async Task<(AiHttpProvider Provider, AiConfig Config, bool Remote)> BuildProviderAsync(CancellationToken cancellationToken)
    {
        var config = await LoadAsync(cancellationToken) ?? throw new AiNotConfiguredException();
        var definition = catalog.FindById(config.ProviderId) ?? throw new InvalidDataException("Fournisseur d'IA inconnu.");
        var endpoint = AiProviderCatalog.ValidateEndpoint(definition, config.Endpoint);
        var key = config.HasKey ? await secrets.GetAsync(SecretId(definition.Id), cancellationToken) : null;
        if (definition.RequiresKey && key is null)
        {
            throw new InvalidOperationException("La clé d'API est introuvable dans le trousseau. Reconnectez le fournisseur.");
        }

        return (new AiHttpProvider(definition, endpoint, config.Model, key, http), config, AiProviderCatalog.IsRemote(endpoint));
    }

    private async Task AppendAuditAsync(AiAuditEntry entry, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        if (File.Exists(AuditPath) && new FileInfo(AuditPath).Length > MaxAuditBytes)
        {
            var kept = (await File.ReadAllLinesAsync(AuditPath, cancellationToken)).TakeLast(50);
            await File.WriteAllLinesAsync(AuditPath, kept, cancellationToken);
        }

        await File.AppendAllTextAsync(AuditPath, JsonSerializer.Serialize(entry, Json) + "\n", cancellationToken);
    }

    private async Task<AiConfig?> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(ConfigPath))
        {
            return null;
        }

        if (new FileInfo(ConfigPath).Length > 16_384)
        {
            throw new InvalidDataException("Configuration d'IA invalide.");
        }

        var text = await File.ReadAllTextAsync(ConfigPath, cancellationToken);
        return JsonSerializer.Deserialize<AiConfig>(text, Json) ?? throw new InvalidDataException("Configuration d'IA invalide.");
    }

    private async Task SaveAsync(AiConfig config, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        var temporary = ConfigPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(config, Json), cancellationToken);
        File.Move(temporary, ConfigPath, overwrite: true);
    }

    private static string SecretId(string providerId) => "ai-" + providerId;

    private sealed record AiConfig(string ProviderId, string Endpoint, string Model, bool Consented, bool HasKey);
}
