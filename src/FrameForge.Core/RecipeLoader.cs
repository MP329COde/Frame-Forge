using System.Text.Json;
using System.Text.Json.Serialization;

namespace FrameForge.Core;

public static class RecipeLoader
{
    public const int CurrentSchemaVersion = 1;

    private const int MaximumRecipeBytes = 1_048_576;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32,
        Converters =
        {
            new JsonStringEnumConverter<FrameworkSupportLevel>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<RecipeTool>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };

    public static RecipeDefinition Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var json = ReadBounded(stream);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        var root = document.RootElement;
        EnsureRequiredProperties(
            root,
            "schemaVersion",
            "id",
            "version",
            "frameworkId",
            "name",
            "supportLevel",
            "requiredTools",
            "variables",
            "modules",
            "generator",
            "operations");
        RejectDuplicateProperties(root);

        var schemaVersion = root.GetProperty("schemaVersion");
        if (schemaVersion.ValueKind != JsonValueKind.Number
            || !schemaVersion.TryGetInt32(out var version)
            || version != CurrentSchemaVersion)
        {
            throw new JsonException($"Version de schéma de recette non prise en charge : « {schemaVersion} ».");
        }

        EnsureArrayOfObjectsHaveRequiredProperties(
            root.GetProperty("variables"),
            "id",
            "description",
            "required",
            "secret");
        EnsureGeneratorProperties(root.GetProperty("generator"));
        EnsureOperationProperties(root.GetProperty("operations"));

        var recipe = JsonSerializer.Deserialize<RecipeDefinition>(json, SerializerOptions)
            ?? throw new JsonException("La recette est vide.");
        Validate(recipe);
        return recipe;
    }

    private static byte[] ReadBounded(Stream stream)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > MaximumRecipeBytes)
            {
                throw new JsonException($"Une recette ne peut pas dépasser {MaximumRecipeBytes} octets.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static void EnsureRequiredProperties(JsonElement element, params string[] required)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Une recette doit être un objet JSON.");
        }

        foreach (var property in required)
        {
            if (!element.TryGetProperty(property, out _))
            {
                throw new JsonException($"Champ obligatoire manquant : « {property} ».");
            }
        }
    }

    private static void EnsureArrayOfObjectsHaveRequiredProperties(JsonElement array, params string[] required)
    {
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Les variables doivent être une liste.");
        }

        foreach (var element in array.EnumerateArray())
        {
            EnsureRequiredProperties(element, required);
        }
    }

    private static void EnsureGeneratorProperties(JsonElement generator)
    {
        if (generator.ValueKind != JsonValueKind.Object
            || !generator.TryGetProperty("kind", out var kind)
            || kind.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("Le générateur doit déclarer un type connu.");
        }

        var required = kind.GetString() switch
        {
            "dotnet-template" => new[] { "kind", "templateName", "targetFramework", "expectedFiles" },
            "create-vite" => new[] { "kind", "packageVersion", "templateName", "expectedFiles" },
            _ => throw new JsonException($"Type de générateur inconnu : « {kind.GetString()} ».")
        };
        EnsureRequiredProperties(generator, required);
    }

    private static void EnsureOperationProperties(JsonElement operations)
    {
        if (operations.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Les opérations doivent être une liste.");
        }

        foreach (var operation in operations.EnumerateArray())
        {
            if (operation.ValueKind != JsonValueKind.Object
                || !operation.TryGetProperty("kind", out var kind)
                || kind.ValueKind != JsonValueKind.String)
            {
                throw new JsonException("Chaque opération doit déclarer un type connu.");
            }

            var required = kind.GetString() switch
            {
                "add-package-reference" => new[] { "kind", "packageId", "version" },
                "set-configuration-value" => new[] { "kind", "file", "key", "value" },
                _ => throw new JsonException($"Type d’opération inconnu : « {kind.GetString()} ».")
            };
            EnsureRequiredProperties(operation, required);
        }
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name))
                    {
                        throw new JsonException($"Propriété dupliquée : « {property.Name} ».");
                    }

                    RejectDuplicateProperties(property.Value);
                }

                break;
            case JsonValueKind.Array:
                foreach (var value in element.EnumerateArray())
                {
                    RejectDuplicateProperties(value);
                }

                break;
        }
    }

    private static void Validate(RecipeDefinition recipe)
    {
        if (recipe.SchemaVersion != CurrentSchemaVersion)
        {
            throw new JsonException($"Version de schéma de recette non prise en charge : {recipe.SchemaVersion}.");
        }

        if (!IsValidId(recipe.Id) || !IsValidId(recipe.FrameworkId))
        {
            throw new JsonException("L’identifiant de la recette ou du framework est invalide.");
        }

        if (!IsValidVersion(recipe.Version)
            || string.IsNullOrWhiteSpace(recipe.Name)
            || recipe.Name.Length > 120
            || recipe.Name.Any(char.IsControl)
            || !Enum.IsDefined(recipe.SupportLevel))
        {
            throw new JsonException($"La recette « {recipe.Id} » contient des métadonnées invalides.");
        }

        if (recipe.RequiredTools is null
            || recipe.Variables is null
            || recipe.Modules is null
            || recipe.Generator is null
            || recipe.Operations is null)
        {
            throw new JsonException($"La recette « {recipe.Id} » contient une liste obligatoire vide ou nulle.");
        }

        if (recipe.RequiredTools.Any(tool => !Enum.IsDefined(tool))
            || recipe.RequiredTools.Distinct().Count() != recipe.RequiredTools.Count)
        {
            throw new JsonException($"La recette « {recipe.Id} » contient des outils invalides ou dupliqués.");
        }

        var variableIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in recipe.Variables)
        {
            if (variable is null
                || !IsValidVariableId(variable.Id)
                || string.IsNullOrWhiteSpace(variable.Description)
                || variable.Description.Length > 500
                || variable.Description.Any(char.IsControl)
                || !variableIds.Add(variable.Id))
            {
                throw new JsonException($"La recette « {recipe.Id} » contient une variable invalide ou dupliquée.");
            }
        }

        var moduleIds = new HashSet<string>(StringComparer.Ordinal);
        if (recipe.Modules.Any(module => !IsValidId(module) || !moduleIds.Add(module)))
        {
            throw new JsonException($"La recette « {recipe.Id} » contient un module invalide ou dupliqué.");
        }

        ValidateGenerator(recipe);
        foreach (var operation in recipe.Operations)
        {
            ValidateOperation(recipe.Id, operation);
        }
    }

    private static void ValidateGenerator(RecipeDefinition recipe)
    {
        IReadOnlyList<string> expectedFiles;
        switch (recipe.Generator)
        {
            case DotnetTemplateGenerator generator:
                if (!recipe.RequiredTools.Contains(RecipeTool.Dotnet)
                    || generator.TemplateName is not ("webapi" or "avalonia.app")
                    || !IsValidTargetFramework(generator.TargetFramework))
                {
                    throw new JsonException($"Le générateur .NET de la recette « {recipe.Id} » est invalide.");
                }

                expectedFiles = generator.ExpectedFiles;
                break;
            case CreateViteGenerator generator:
                if (!recipe.RequiredTools.Contains(RecipeTool.Npm)
                    || !IsValidVersion(generator.PackageVersion)
                    || generator.TemplateName != "react-ts")
                {
                    throw new JsonException($"Le générateur Vite de la recette « {recipe.Id} » est invalide.");
                }

                expectedFiles = generator.ExpectedFiles;
                break;
            default:
                throw new JsonException($"Le générateur de la recette « {recipe.Id} » n’est pas pris en charge.");
        }

        if (expectedFiles is null
            || expectedFiles.Count == 0
            || expectedFiles.Any(path => !IsSafeRelativePath(path, allowProjectNamePlaceholder: true))
            || expectedFiles.Distinct(StringComparer.Ordinal).Count() != expectedFiles.Count)
        {
            throw new JsonException($"La recette « {recipe.Id} » contient des fichiers attendus invalides.");
        }
    }

    private static void ValidateOperation(string recipeId, RecipeOperation operation)
    {
        switch (operation)
        {
            case AddPackageReferenceOperation package:
                if (!IsValidPackageId(package.PackageId) || !IsValidVersion(package.Version))
                {
                    throw new JsonException($"La recette « {recipeId} » contient une référence de paquet invalide.");
                }

                break;
            case SetConfigurationValueOperation setting:
                if (!IsSafeRelativePath(setting.File)
                    || string.IsNullOrWhiteSpace(setting.Key)
                    || setting.Key.Length > 256
                    || setting.Key.Any(char.IsControl)
                    || setting.Value is null
                    || setting.Value.Length > 4096
                    || setting.Value.Any(character => character == '\0'))
                {
                    throw new JsonException($"La recette « {recipeId} » contient une valeur de configuration invalide.");
                }

                break;
            default:
                throw new JsonException($"La recette « {recipeId} » contient une opération non autorisée.");
        }
    }

    private static bool IsValidId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 80
        && (value[0] is >= 'a' and <= 'z' or >= '0' and <= '9')
        && value.All(character =>
            character is (>= 'a' and <= 'z')
                or (>= '0' and <= '9')
                or '-')
        && !value.EndsWith('-')
        && !value.Contains("--", StringComparison.Ordinal);

    private static bool IsValidVariableId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 64
        && char.IsAsciiLetter(value[0])
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private static bool IsValidVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var versionParts = value.Split('-', 2);
        var numericParts = versionParts[0].Split('.');
        return numericParts.Length == 3
            && numericParts.All(part => part.Length > 0
                && part.All(character => character is >= '0' and <= '9'))
            && (versionParts.Length == 1
                || versionParts[1].Length > 0
                    && versionParts[1].All(character =>
                        char.IsAsciiLetterOrDigit(character) || character is '.' or '-'));
    }

    private static bool IsValidTargetFramework(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.StartsWith("net", StringComparison.Ordinal)
        && value.Length > 3
        && value[3..].Split('.').All(part => part.Length > 0 && part.All(char.IsAsciiDigit));

    private static bool IsValidPackageId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 100
        && char.IsAsciiLetterOrDigit(value[0])
        && value.All(character =>
            char.IsAsciiLetterOrDigit(character)
                || character is '.' or '_' or '-');

    private static bool IsSafeRelativePath(string? value, bool allowProjectNamePlaceholder = false)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > 260
            || value[0] == '/'
            || value.Contains('\\')
            || value.Contains(':')
            || value.Any(char.IsControl))
        {
            return false;
        }

        var path = value;
        if (allowProjectNamePlaceholder)
        {
            path = path.Replace("{projectName}", "FrameForgeProject", StringComparison.Ordinal);
        }

        if (path.Contains('{') || path.Contains('}'))
        {
            return false;
        }

        return path.Split('/').All(segment => segment.Length > 0 && segment is not ("." or ".."));
    }
}
