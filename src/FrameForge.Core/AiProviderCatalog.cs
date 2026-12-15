using System.Text.Json;
using System.Text.RegularExpressions;

namespace FrameForge.Core;

public enum AiConnectionKind
{
    Local,
    ApiKey,
    Custom
}

public enum AiProtocol
{
    OpenAiCompatible,
    AnthropicMessages
}

public sealed record AiProviderDefinition(
    string Id,
    string Name,
    AiConnectionKind Connection,
    AiProtocol Protocol,
    string? DefaultEndpoint,
    string? AllowedHost,
    bool RequiresKey,
    string Policy,
    string PolicyUrl,
    string VerifiedOn)
{
    /// <summary>True when the description leaves the machine (anything but loopback).</summary>
    public bool IsRemoteByDefault => Connection == AiConnectionKind.ApiKey;
}

public sealed record AiUnsupportedRoute(string Id, string Name, string Reason, string SourceUrl, string VerifiedOn);

public sealed class AiProviderCatalog
{
    private static readonly Regex IdPattern = new("\\A[a-z0-9][a-z0-9-]{0,31}\\z", RegexOptions.CultureInvariant);
    private static readonly Regex DatePattern = new("\\A\\d{4}-\\d{2}-\\d{2}\\z", RegexOptions.CultureInvariant);

    private AiProviderCatalog(IReadOnlyList<AiProviderDefinition> providers, IReadOnlyList<AiUnsupportedRoute> unsupportedRoutes)
    {
        Providers = providers;
        UnsupportedRoutes = unsupportedRoutes;
    }

    public IReadOnlyList<AiProviderDefinition> Providers { get; }

    public IReadOnlyList<AiUnsupportedRoute> UnsupportedRoutes { get; }

    public AiProviderDefinition? FindById(string? id) =>
        Providers.FirstOrDefault(provider => string.Equals(provider.Id, id, StringComparison.Ordinal));

    public static AiProviderCatalog LoadEmbedded()
    {
        using var stream = typeof(AiProviderCatalog).Assembly.GetManifestResourceStream("FrameForge.Core.catalog.ai-providers.json")
            ?? throw new InvalidDataException("Le catalogue des fournisseurs d'IA intégré est introuvable.");
        return Load(stream);
    }

    public static AiProviderCatalog Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 16 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || GetInt(root, "schemaVersion") != 1)
        {
            throw new InvalidDataException("Catalogue des fournisseurs d'IA : version de schéma non prise en charge.");
        }

        var providers = new List<AiProviderDefinition>();
        foreach (var item in GetArray(root, "providers"))
        {
            providers.Add(ParseProvider(item));
        }

        var routes = new List<AiUnsupportedRoute>();
        foreach (var item in GetArray(root, "unsupportedRoutes"))
        {
            var route = new AiUnsupportedRoute(
                GetString(item, "id"), GetString(item, "name"), GetString(item, "reason"),
                GetString(item, "sourceUrl"), GetString(item, "verifiedOn"));
            RequireId(route.Id);
            RequireHttps(route.SourceUrl);
            RequireDate(route.VerifiedOn);
            routes.Add(route);
        }

        if (providers.Select(provider => provider.Id).Concat(routes.Select(route => route.Id))
            .GroupBy(id => id, StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            throw new InvalidDataException("Catalogue des fournisseurs d'IA : identifiants dupliqués.");
        }

        return new AiProviderCatalog(providers.AsReadOnly(), routes.AsReadOnly());
    }

    /// <summary>
    /// Validates an endpoint for a provider. Remote providers are pinned to their fixed HTTPS host;
    /// local providers must stay on loopback; custom endpoints are loopback or explicit HTTPS.
    /// </summary>
    public static Uri ValidateEndpoint(AiProviderDefinition provider, string? endpoint)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var text = string.IsNullOrWhiteSpace(endpoint) ? provider.DefaultEndpoint : endpoint;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2048
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("Point de terminaison invalide : URL absolue sans identifiants, requête ni fragment requise.");
        }

        var httpsOk = uri.Scheme == Uri.UriSchemeHttps;
        var httpOk = uri.Scheme == Uri.UriSchemeHttp;
        switch (provider.Connection)
        {
            case AiConnectionKind.ApiKey:
                if (!httpsOk || !string.Equals(uri.Host, provider.AllowedHost, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException($"Ce fournisseur n'accepte que HTTPS vers {provider.AllowedHost}.");
                }

                break;
            case AiConnectionKind.Local:
                if (!(httpOk || httpsOk) || !uri.IsLoopback)
                {
                    throw new ArgumentException("Un fournisseur local doit rester en boucle locale (localhost, 127.0.0.1 ou ::1).");
                }

                break;
            default:
                if (!httpsOk && !(httpOk && uri.IsLoopback))
                {
                    throw new ArgumentException("Un point de terminaison personnalisé doit être en boucle locale ou en HTTPS.");
                }

                break;
        }

        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    /// <summary>True when the validated endpoint is not on this machine, so consent is required.</summary>
    public static bool IsRemote(Uri endpoint) => !endpoint.IsLoopback;

    private static AiProviderDefinition ParseProvider(JsonElement item)
    {
        var id = GetString(item, "id");
        RequireId(id);
        var connection = GetString(item, "connection") switch
        {
            "local" => AiConnectionKind.Local,
            "apiKey" => AiConnectionKind.ApiKey,
            "custom" => AiConnectionKind.Custom,
            _ => throw new InvalidDataException($"Fournisseur {id} : type de connexion inconnu.")
        };
        var protocol = GetString(item, "protocol") switch
        {
            "openai" => AiProtocol.OpenAiCompatible,
            "anthropic" => AiProtocol.AnthropicMessages,
            _ => throw new InvalidDataException($"Fournisseur {id} : protocole inconnu.")
        };
        var provider = new AiProviderDefinition(
            id, GetString(item, "name"), connection, protocol,
            GetOptionalString(item, "defaultEndpoint"), GetOptionalString(item, "allowedHost"),
            item.GetProperty("requiresKey").GetBoolean(),
            GetString(item, "policy"), GetString(item, "policyUrl"), GetString(item, "verifiedOn"));
        RequireHttps(provider.PolicyUrl);
        RequireDate(provider.VerifiedOn);
        if (connection == AiConnectionKind.ApiKey && (string.IsNullOrEmpty(provider.AllowedHost) || !provider.RequiresKey))
        {
            throw new InvalidDataException($"Fournisseur {id} : un hôte HTTPS fixe et une clé sont obligatoires.");
        }

        if (connection != AiConnectionKind.Custom)
        {
            _ = ValidateEndpoint(provider, provider.DefaultEndpoint);
        }

        return provider;
    }

    private static void RequireId(string id)
    {
        if (!IdPattern.IsMatch(id))
        {
            throw new InvalidDataException($"Identifiant invalide : {id}.");
        }
    }

    private static void RequireHttps(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidDataException($"Lien officiel invalide (HTTPS requis) : {url}.");
        }
    }

    private static void RequireDate(string date)
    {
        if (!DatePattern.IsMatch(date))
        {
            throw new InvalidDataException($"Date de vérification invalide : {date}.");
        }
    }

    private static IEnumerable<JsonElement> GetArray(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().ToArray()
            : throw new InvalidDataException($"Propriété manquante : {name}.");

    private static string GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new InvalidDataException($"Propriété texte manquante ou vide : {name}.");

    private static string? GetOptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int GetInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : -1;
}
