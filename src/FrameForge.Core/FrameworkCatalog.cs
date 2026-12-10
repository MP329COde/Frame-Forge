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

    private readonly List<FrameworkDefinition> frameworks;

    private FrameworkCatalog(IReadOnlyList<FrameworkDefinition> frameworks)
    {
        this.frameworks = frameworks.ToList();
    }

    public IReadOnlyList<FrameworkDefinition> Frameworks => frameworks.AsReadOnly();

    public void AddPersonalRecipes(IReadOnlyList<RecipeDefinition> recipes)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        var additions = new List<FrameworkDefinition>(recipes.Count);
        foreach (var recipe in recipes)
        {
            using var stream = new MemoryStream(RecipeLoader.Serialize(recipe), writable: false);
            var validated = RecipeLoader.Load(stream);
            if (validated.Id != validated.FrameworkId || validated.Metadata is null)
            {
                throw new InvalidDataException("Une recette personnelle doit posséder ses propres métadonnées et identifiants de framework.");
            }

            var baseId = validated.Generator switch
            {
                DotnetTemplateGenerator { TemplateName: "webapi" } => "asp-net-core",
                DotnetTemplateGenerator { TemplateName: "avalonia.app" } => "avalonia",
                CreateViteGenerator => "react",
                _ => throw new InvalidDataException("Le générateur de la recette personnelle n’est pas pris en charge.")
            };
            var baseFramework = FindById(baseId)
                ?? throw new InvalidDataException("Le framework de base de la recette personnelle est absent du catalogue.");
            additions.Add(new FrameworkDefinition(
                validated.Id, validated.Name, validated.Metadata.Language, "Personnel",
                validated.Metadata.Description, baseFramework.DocumentationUrl,
                $"frameforge new MonProjet --template {validated.Id} --dir .",
                FrameworkSupportLevel.Experimental)
            {
                RecipeIds = [validated.Id],
                AssociatedFrameworkIds = [baseId],
                Limitations = ["Recette locale personnelle, non vérifiée sur les trois systèmes."]
            });
        }

        Validate(frameworks.Concat(additions).ToArray());
        frameworks.AddRange(additions);
    }

    public static FrameworkCatalog LoadEmbedded()
    {
        var assembly = typeof(FrameworkCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("FrameForge.Core.catalog.frameworks.json")
            ?? throw new InvalidDataException("Le catalogue de frameworks intégré est introuvable.");
        return Load(stream);
    }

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
                || Contains(framework.Description, query)
                || ContainsAny(framework.UseCases, query)
                || ContainsAny(framework.Strengths, query)
                || ContainsAny(framework.Limitations, query)
                || ContainsAny(framework.Prerequisites, query))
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

    private static bool ContainsAny(IReadOnlyList<string> values, string query) =>
        values.Any(value => Contains(value, query));

    private static void Validate(IReadOnlyList<FrameworkDefinition> frameworks)
    {
        var identifiers = new HashSet<string>(StringComparer.Ordinal);

        foreach (var framework in frameworks)
        {
            if (!IsValidIdentifier(framework.Id))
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

            ValidateTextList(framework.Id, "cas d’utilisation", framework.UseCases);
            ValidateTextList(framework.Id, "points forts", framework.Strengths);
            ValidateTextList(framework.Id, "limites", framework.Limitations);
            ValidateTextList(framework.Id, "prérequis", framework.Prerequisites);
            ValidateIdentifierList(framework.Id, "frameworks associés", framework.AssociatedFrameworkIds);
            ValidateIdentifierList(framework.Id, "recettes", framework.RecipeIds);
        }

        foreach (var framework in frameworks)
        {
            foreach (var associatedFrameworkId in framework.AssociatedFrameworkIds)
            {
                if (!identifiers.Contains(associatedFrameworkId))
                {
                    throw new InvalidDataException(
                        $"Le framework « {framework.Id} » référence un framework associé inconnu : « {associatedFrameworkId} ».");
                }

                if (string.Equals(framework.Id, associatedFrameworkId, StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        $"Le framework « {framework.Id} » ne peut pas être associé à lui-même.");
                }
            }
        }
    }

    private static void ValidateTextList(
        string frameworkId,
        string fieldName,
        IReadOnlyList<string>? values)
    {
        if (values is null
            || values.Any(string.IsNullOrWhiteSpace)
            || values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Count)
        {
            throw new InvalidDataException(
                $"La liste « {fieldName} » du framework « {frameworkId} » est vide, dupliquée ou invalide.");
        }
    }

    private static void ValidateIdentifierList(
        string frameworkId,
        string fieldName,
        IReadOnlyList<string>? values)
    {
        ValidateTextList(frameworkId, fieldName, values);
        if (values!.Any(value => !IsValidIdentifier(value)))
        {
            throw new InvalidDataException(
                $"La liste « {fieldName} » du framework « {frameworkId} » contient un identifiant invalide.");
        }
    }

    private static bool IsValidIdentifier(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier)
        && identifier.All(character =>
            character is (>= 'a' and <= 'z')
                or (>= '0' and <= '9')
                or '-')
        && !identifier.StartsWith('-')
        && !identifier.EndsWith('-')
        && !identifier.Contains("--", StringComparison.Ordinal);
}
