using System.Text.Json;
using System.Xml;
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
            new JsonStringEnumConverter<RecipeTool>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<RecipePackageManager>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<RecipeFileFormat>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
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
            "templates",
            "steps");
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
            "variables",
            "id",
            "description",
            "required",
            "secret");
        EnsureToolRequirements(root.GetProperty("requiredTools"));
        EnsureGeneratorProperties(root.GetProperty("generator"));
        EnsureTemplates(root.GetProperty("templates"));
        EnsureSteps(root.GetProperty("steps"));
        if (root.TryGetProperty("metadata", out var metadata) && metadata.ValueKind != JsonValueKind.Null)
        {
            EnsureRequiredProperties(metadata, "description", "language");
        }
        if (root.TryGetProperty("options", out var options) && options.ValueKind != JsonValueKind.Null)
        {
            EnsureRequiredProperties(options, "allowInitializeGit", "architectures", "licenses");
            EnsureStringArray(options.GetProperty("architectures"), "architectures");
            EnsureStringArray(options.GetProperty("licenses"), "licenses");
        }

        var recipe = JsonSerializer.Deserialize<RecipeDefinition>(json, SerializerOptions)
            ?? throw new JsonException("La recette est vide.");
        Validate(recipe);
        return recipe;
    }

    public static byte[] Serialize(RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var json = JsonSerializer.SerializeToUtf8Bytes(recipe, SerializerOptions);
        if (json.Length > MaximumRecipeBytes)
        {
            throw new JsonException($"Une recette ne peut pas dépasser {MaximumRecipeBytes} octets.");
        }

        using var stream = new MemoryStream(json, writable: false);
        _ = Load(stream);
        return json;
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

    private static void EnsureArrayOfObjectsHaveRequiredProperties(
        JsonElement array,
        string arrayName,
        params string[] required)
    {
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException($"Le champ « {arrayName} » doit être une liste.");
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
            "declarative-files" => new[] { "kind" },
            _ => throw new JsonException($"Type de générateur inconnu : « {kind.GetString()} ».")
        };
        EnsureRequiredProperties(generator, required);
    }

    private static void EnsureToolRequirements(JsonElement tools)
    {
        if (tools.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Les outils requis doivent être une liste.");
        }

        foreach (var tool in tools.EnumerateArray())
        {
            EnsureRequiredProperties(tool, "tool", "versionRanges");
            EnsureArrayOfObjectsHaveRequiredProperties(
                tool.GetProperty("versionRanges"),
                "versionRanges",
                "minimumVersion",
                "maximumVersion",
                "includeMinimum",
                "includeMaximum");
        }
    }

    private static void EnsureTemplates(JsonElement templates)
    {
        if (templates.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Les gabarits doivent être une liste.");
        }

        foreach (var template in templates.EnumerateArray())
        {
            EnsureRequiredProperties(template, "id", "files");
            EnsureArrayOfObjectsHaveRequiredProperties(
                template.GetProperty("files"),
                "files",
                "sourcePath",
                "destinationPath");
        }
    }

    private static void EnsureSteps(JsonElement steps)
    {
        if (steps.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Les étapes doivent être une liste ordonnée.");
        }

        foreach (var step in steps.EnumerateArray())
        {
            if (step.ValueKind != JsonValueKind.Object
                || !step.TryGetProperty("kind", out var kind)
                || kind.ValueKind != JsonValueKind.String)
            {
                throw new JsonException("Chaque étape doit déclarer un type connu.");
            }

            var required = kind.GetString() switch
            {
                "run-executable" => new[] { "kind", "tool", "arguments", "timeoutSeconds", "requiresNetwork" },
                "copy-template" => new[] { "kind", "templateId", "destinationPath" },
                "create-file" => new[] { "kind", "filePath", "content" },
                "set-structured-value" => new[] { "kind", "filePath", "format", "key", "value" },
                "add-package-reference" => new[] { "kind", "manager", "packageId", "version" },
                "initialize-git" => new[] { "kind" },
                _ => throw new JsonException($"Type d’étape inconnu : « {kind.GetString()} ».")
            };
            EnsureRequiredProperties(step, required);
            if (kind.GetString() == "run-executable")
            {
                EnsureStringArray(step.GetProperty("arguments"), "arguments");
            }
        }
    }

    private static void EnsureStringArray(JsonElement array, string propertyName)
    {
        if (array.ValueKind != JsonValueKind.Array
            || array.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        {
            throw new JsonException($"Le champ « {propertyName} » doit être une liste de chaînes.");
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
            || recipe.Templates is null
            || recipe.Steps is null)
        {
            throw new JsonException($"La recette « {recipe.Id} » contient une liste obligatoire vide ou nulle.");
        }

        ValidateTools(recipe);
        if (recipe.Metadata is { } metadata
            && (string.IsNullOrWhiteSpace(metadata.Description)
                || metadata.Description.Length > 500
                || metadata.Description.Any(character => char.IsControl(character) && character is not '\r' and not '\n' and not '\t')
                || string.IsNullOrWhiteSpace(metadata.Language)
                || metadata.Language.Length > 64
                || metadata.Language.Any(char.IsControl)))
        {
            throw new JsonException("Les métadonnées du brouillon sont invalides.");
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
        if (recipe.Options is { } options
            && (options.Architectures is null
                || options.Architectures.Distinct(StringComparer.Ordinal).Count() != options.Architectures.Count
                || options.Architectures.Any(value => value is not ("minimal" or "controllers"))
                || (options.Architectures.Count > 0
                    && (recipe.Generator is not DotnetTemplateGenerator { TemplateName: "webapi" }
                        || options.Architectures.Count != 2
                        || options.Architectures[0] != "minimal"
                        || options.Architectures[1] != "controllers"))
                || options.Licenses is null
                || options.Licenses.Distinct(StringComparer.Ordinal).Count() != options.Licenses.Count
                || options.Licenses.Any(value => value != "MIT")))
        {
            throw new JsonException("Les architectures déclarées sont invalides ou incompatibles avec le générateur.");
        }
        ValidateTemplates(recipe);
        ValidateSteps(recipe);
    }

    private static void ValidateTools(RecipeDefinition recipe)
    {
        var toolIds = new HashSet<RecipeTool>();
        foreach (var requirement in recipe.RequiredTools)
        {
            if (requirement is null
                || !Enum.IsDefined(requirement.Tool)
                || !toolIds.Add(requirement.Tool)
                || requirement.VersionRanges is null
                || requirement.VersionRanges.Any(range => range is null || !IsValidVersionRange(range)))
            {
                throw new JsonException($"La recette « {recipe.Id} » contient des outils ou plages de versions invalides.");
            }
        }
    }

    private static bool IsValidVersionRange(RecipeVersionRange range)
    {
        if (range.MinimumVersion is null && range.MaximumVersion is null)
        {
            return false;
        }

        Version? minimum = null;
        Version? maximum = null;
        if (range.MinimumVersion is not null && !TryParseNumericVersion(range.MinimumVersion, out minimum)
            || range.MaximumVersion is not null && !TryParseNumericVersion(range.MaximumVersion, out maximum))
        {
            return false;
        }

        if (minimum is null || maximum is null)
        {
            return true;
        }

        var comparison = minimum.CompareTo(maximum);
        return comparison < 0 || comparison == 0 && range.IncludeMinimum && range.IncludeMaximum;
    }

    private static void ValidateGenerator(RecipeDefinition recipe)
    {
        IReadOnlyList<string> expectedFiles;
        switch (recipe.Generator)
        {
            case DeclarativeFilesGenerator:
                return;
            case DotnetTemplateGenerator generator:
                if (!HasTool(recipe, RecipeTool.Dotnet)
                    || generator.TemplateName is not ("webapi" or "avalonia.app")
                    || !IsValidTargetFramework(generator.TargetFramework))
                {
                    throw new JsonException($"Le générateur .NET de la recette « {recipe.Id} » est invalide.");
                }

                expectedFiles = generator.ExpectedFiles;
                break;
            case CreateViteGenerator generator:
                if (!HasTool(recipe, RecipeTool.Npm)
                    || !HasTool(recipe, RecipeTool.Node)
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

    private static void ValidateTemplates(RecipeDefinition recipe)
    {
        var templateIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var template in recipe.Templates)
        {
            if (template is null
                || !IsValidId(template.Id)
                || !templateIds.Add(template.Id)
                || template.Files is null
                || template.Files.Count == 0)
            {
                throw new JsonException($"La recette « {recipe.Id} » contient un gabarit invalide ou dupliqué.");
            }

            var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in template.Files)
            {
                if (file is null
                    || !IsSafeRelativePath(file.SourcePath)
                    || !IsSafeRelativePath(file.DestinationPath, allowProjectNamePlaceholder: true)
                    || !destinations.Add(file.DestinationPath))
                {
                    throw new JsonException($"Le gabarit « {template.Id} » contient un chemin invalide ou dupliqué.");
                }
            }
        }
    }

    private static void ValidateSteps(RecipeDefinition recipe)
    {
        var templateIds = recipe.Templates.Select(template => template.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var step in recipe.Steps)
        {
            var isValid = step switch
            {
                RunExecutableRecipeStep run =>
                    Enum.IsDefined(run.Tool)
                    && HasTool(recipe, run.Tool)
                    && run.Arguments is not null
                    && run.Arguments.Count <= 128
                    && run.TimeoutSeconds is >= 1 and <= 3600
                    && run.Arguments.All(argument =>
                        argument is not null
                        && argument.Length <= 2048
                        && !argument.Any(char.IsControl)),
                CopyTemplateRecipeStep copy =>
                    templateIds.Contains(copy.TemplateId)
                    && IsSafeRelativePath(copy.DestinationPath, allowProjectNamePlaceholder: true),
                CreateFileRecipeStep file =>
                    IsSafeRelativePath(file.FilePath, allowProjectNamePlaceholder: true)
                    && file.Content is not null
                    && file.Content.Length <= 64_000
                    && !file.Content.Contains('\0')
                    && HasValidVariableReferences(file.Content, recipe.Variables),
                SetStructuredValueRecipeStep setting =>
                    Enum.IsDefined(setting.Format)
                    && IsSafeRelativePath(setting.FilePath)
                    && !string.IsNullOrWhiteSpace(setting.Key)
                    && setting.Key.Length <= 256
                    && !setting.Key.Any(char.IsControl)
                    && (setting.Format != RecipeFileFormat.Xml || IsValidXmlElementName(setting.Key))
                    && setting.Value is not null
                    && setting.Value.Length <= 4096
                    && !setting.Value.Contains('\0'),
                AddPackageReferenceRecipeStep package =>
                    Enum.IsDefined(package.Manager)
                    && HasTool(recipe, package.Manager == RecipePackageManager.Dotnet ? RecipeTool.Dotnet : RecipeTool.Npm)
                    && IsValidPackageId(package.PackageId)
                    && IsValidVersion(package.Version),
                InitializeGitRecipeStep => HasTool(recipe, RecipeTool.Git),
                _ => false
            };

            if (!isValid)
            {
                throw new JsonException($"La recette « {recipe.Id} » contient une étape invalide ou non autorisée.");
            }
        }
    }

    private static bool HasTool(RecipeDefinition recipe, RecipeTool tool) =>
        recipe.RequiredTools.Any(requirement => requirement.Tool == tool);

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

    private static bool IsValidXmlElementName(string value)
    {
        try
        {
            XmlConvert.VerifyNCName(value);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static bool IsValidVariableId(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= 64
        && (char.IsAsciiLetter(value[0]) || value[0] == '_')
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

    private static bool TryParseNumericVersion(string? value, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Split('.');
        if (parts.Length != 3
            || parts.Any(part => part.Length == 0 || !part.All(char.IsAsciiDigit))
            || !Version.TryParse(value, out var parsed))
        {
            return false;
        }

        version = parsed;
        return true;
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

        return FrameworkRecipeBuilder.ValidateRelativeFilePath(path).Length == 0;
    }

    private static bool HasValidVariableReferences(string content, IReadOnlyList<RecipeVariable> variables)
    {
        var remainder = System.Text.RegularExpressions.Regex.Replace(
            content,
            @"\{\{([A-Za-z_][A-Za-z0-9_]*)\}\}",
            match => variables.Any(variable => variable.Id == match.Groups[1].Value && !variable.Secret)
                ? string.Empty
                : "{{invalid}}",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return !remainder.Contains("{{", StringComparison.Ordinal);
    }
}
