using System.Text.Json;
using System.Text.Json.Serialization;

namespace FrameForge.Core;

public static class ModuleLoader
{
    public const int CurrentSchemaVersion = 1;

    private const int MaximumModuleBytes = 1_048_576;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32,
        Converters =
        {
            new JsonStringEnumConverter<ModuleOperationKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };

    public static ModuleDefinition Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var json = ReadBounded(stream);
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        var root = document.RootElement;
        EnsureRequiredProperties(
            root,
            "schemaVersion",
            "id",
            "name",
            "description",
            "supportedFrameworkIds",
            "dependencies",
            "conflictsWith",
            "operations");
        RejectDuplicateProperties(root);

        var schemaVersion = root.GetProperty("schemaVersion");
        if (schemaVersion.ValueKind != JsonValueKind.Number
            || !schemaVersion.TryGetInt32(out var version)
            || version != CurrentSchemaVersion)
        {
            throw new JsonException($"Unsupported module schema version: '{schemaVersion}'.");
        }

        EnsureStringArray(root.GetProperty("supportedFrameworkIds"), "supportedFrameworkIds");
        EnsureStringArray(root.GetProperty("dependencies"), "dependencies");
        EnsureStringArray(root.GetProperty("conflictsWith"), "conflictsWith");
        EnsureOperations(root.GetProperty("operations"));

        var module = JsonSerializer.Deserialize<ModuleDefinition>(json, SerializerOptions)
            ?? throw new JsonException("The module definition is empty.");
        Validate(module);
        return module;
    }

    private static byte[] ReadBounded(Stream stream)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > MaximumModuleBytes)
            {
                throw new JsonException($"A module definition cannot exceed {MaximumModuleBytes} bytes.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static void EnsureRequiredProperties(JsonElement element, params string[] required)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("A module definition must be a JSON object.");
        }

        foreach (var property in required)
        {
            if (!element.TryGetProperty(property, out _))
            {
                throw new JsonException($"Required module field is missing: '{property}'.");
            }
        }
    }

    private static void EnsureStringArray(JsonElement array, string propertyName)
    {
        if (array.ValueKind != JsonValueKind.Array
            || array.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        {
            throw new JsonException($"Module field '{propertyName}' must be an array of strings.");
        }
    }

    private static void EnsureOperations(JsonElement operations)
    {
        if (operations.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Module operations must be an array.");
        }

        foreach (var operation in operations.EnumerateArray())
        {
            EnsureRequiredProperties(operation, "kind", "target", "value");
            var kind = operation.GetProperty("kind");
            if (kind.ValueKind != JsonValueKind.String
                || kind.GetString() is not (
                    "addPackageReference"
                    or "addDevPackageReference"
                    or "setConfigurationValue"
                    or "createFile"))
            {
                throw new JsonException("The module operation kind is not supported.");
            }
        }
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw new JsonException($"Duplicate module field: '{property.Name}'.");
                }

                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RejectDuplicateProperties(item);
            }
        }
    }

    private static void Validate(ModuleDefinition module)
    {
        if (module.SchemaVersion != CurrentSchemaVersion)
        {
            throw new JsonException($"Unsupported module schema version: '{module.SchemaVersion}'.");
        }

        if (!IsValidIdentifier(module.Id)
            || string.IsNullOrWhiteSpace(module.Name)
            || string.IsNullOrWhiteSpace(module.Description))
        {
            throw new JsonException("The module has an invalid identifier or missing metadata.");
        }

        if (module.SupportedFrameworkIds is null
            || module.SupportedFrameworkIds.Count == 0
            || module.Dependencies is null
            || module.ConflictsWith is null
            || module.Operations is null)
        {
            throw new JsonException("The module is missing a required list.");
        }

        ValidateIdentifiers(module.SupportedFrameworkIds, "supportedFrameworkIds");
        ValidateIdentifiers(module.Dependencies, "dependencies");
        ValidateIdentifiers(module.ConflictsWith, "conflictsWith");

        if (module.Operations.Any(operation =>
                operation is null
                || !Enum.IsDefined(operation.Kind)
                || string.IsNullOrWhiteSpace(operation.Target)
                || string.IsNullOrWhiteSpace(operation.Value)
                || !IsValidOperation(operation)))
        {
            throw new JsonException("The module contains an invalid typed operation.");
        }
    }

    private static void ValidateIdentifiers(IReadOnlyList<string> identifiers, string propertyName)
    {
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var identifier in identifiers)
        {
            if (!IsValidIdentifier(identifier) || !unique.Add(identifier))
            {
                throw new JsonException($"Module field '{propertyName}' contains an invalid or duplicate identifier.");
            }
        }
    }

    private static bool IsValidOperation(ModuleOperation operation) =>
        operation.Kind switch
        {
            ModuleOperationKind.AddDevPackageReference =>
                UserPackagePolicy.ValidateName(PackageEcosystem.Npm, operation.Target) is null
                && UserPackagePolicy.ValidateExactVersion(PackageEcosystem.Npm, operation.Value) is null,
            ModuleOperationKind.AddPackageReference when operation.Target.StartsWith('@') =>
                UserPackagePolicy.ValidateName(PackageEcosystem.Npm, operation.Target) is null
                && UserPackagePolicy.ValidateExactVersion(PackageEcosystem.Npm, operation.Value) is null,
            ModuleOperationKind.AddPackageReference =>
                operation.Target.All(character =>
                    char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_')
                && char.IsAsciiLetterOrDigit(operation.Target[0])
                && char.IsAsciiLetterOrDigit(operation.Target[^1])
                && Version.TryParse(operation.Value, out _),
            ModuleOperationKind.SetConfigurationValue =>
                IsSafeConfigurationPath(operation.Target),
            ModuleOperationKind.CreateFile =>
                IsSafeRelativePath(operation.Target)
                && operation.Value.Length <= 262_144
                && !operation.Value.Any(character =>
                    char.IsControl(character) && character is not '\r' and not '\n' and not '\t'),
            _ => false
        };

    private static bool IsSafeRelativePath(string value)
    {
        if (value.Length is 0 or > 260
            || value[0] == '/'
            || value.Contains('\\')
            || value.Contains(':')
            || value.Contains('{')
            || value.Contains('}')
            || value.Any(char.IsControl))
        {
            return false;
        }

        return value.Split('/').All(segment => segment.Length > 0 && segment is not ("." or ".."));
    }

    private static bool IsSafeConfigurationPath(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 260)
        {
            return false;
        }

        return value.Split(':').All(segment =>
            segment.Length > 0
            && char.IsAsciiLetter(segment[0])
            && segment.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_'));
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
