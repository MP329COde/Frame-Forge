using System.Text.Json;
using System.Text.Json.Serialization;

namespace FrameForge.Core;

public sealed class FrameworkCatalog
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<FrameworkSupportLevel>(JsonNamingPolicy.CamelCase) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly IReadOnlyList<FrameworkDefinition> frameworks;

    private FrameworkCatalog(IReadOnlyList<FrameworkDefinition> frameworks)
    {
        this.frameworks = frameworks;
    }

    public IReadOnlyList<FrameworkDefinition> Frameworks => frameworks;

    public static FrameworkCatalog Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var loadedFrameworks = JsonSerializer.Deserialize<List<FrameworkDefinition?>>(stream, SerializerOptions)
            ?? throw new InvalidDataException("Le catalogue ne contient pas de liste de frameworks.");

        var frameworks = new List<FrameworkDefinition>(loadedFrameworks.Count);
        foreach (var framework in loadedFrameworks)
        {
            if (framework is null)
            {
                throw new InvalidDataException("Le catalogue contient une fiche vide.");
            }

            frameworks.Add(framework);
        }

        Validate(frameworks);
        return new FrameworkCatalog(frameworks);
    }

    public IReadOnlyList<FrameworkDefinition> Search(string query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(query))
        {
            return frameworks;
        }

        return frameworks
            .Where(framework =>
                Contains(framework.Name, query)
                || Contains(framework.Id, query)
                || Contains(framework.Language, query)
                || Contains(framework.Category, query)
                || Contains(framework.Description, query))
            .ToArray();
    }

    public FrameworkDefinition? FindById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        return frameworks.FirstOrDefault(framework =>
            string.Equals(framework.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private static bool Contains(string value, string query) =>
        value.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static void Validate(IReadOnlyList<FrameworkDefinition> frameworks)
    {
        var identifiers = new HashSet<string>(StringComparer.Ordinal);

        foreach (var framework in frameworks)
        {
            if (string.IsNullOrWhiteSpace(framework.Id)
                || framework.Id.Any(character =>
                    character is not (>= 'a' and <= 'z')
                        and not (>= '0' and <= '9')
                        and not '-')
                || framework.Id.StartsWith('-')
                || framework.Id.EndsWith('-')
                || framework.Id.Contains("--", StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Identifiant de framework invalide : « {framework.Id} ».");
            }

            if (!identifiers.Add(framework.Id))
            {
                throw new InvalidDataException($"Identifiant de framework dupliqué : « {framework.Id} ».");
            }

            if (string.IsNullOrWhiteSpace(framework.Name)
                || string.IsNullOrWhiteSpace(framework.Language)
                || string.IsNullOrWhiteSpace(framework.Category)
                || string.IsNullOrWhiteSpace(framework.Description)
                || string.IsNullOrWhiteSpace(framework.CreationCommand))
            {
                throw new InvalidDataException($"La fiche « {framework.Id} » contient un champ obligatoire vide.");
            }

            if (string.IsNullOrWhiteSpace(framework.DocumentationUrl)
                || !Uri.TryCreate(framework.DocumentationUrl, UriKind.Absolute, out var documentationUri)
                || documentationUri.Scheme != Uri.UriSchemeHttps
                || string.IsNullOrWhiteSpace(documentationUri.Host))
            {
                throw new InvalidDataException($"URL de documentation invalide pour « {framework.Id} ».");
            }

            if (!Enum.IsDefined(framework.SupportLevel))
            {
                throw new InvalidDataException($"Niveau de support inconnu pour « {framework.Id} ».");
            }
        }
    }
}
