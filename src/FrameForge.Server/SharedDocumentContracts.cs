using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Server;

public sealed record SharedTemplateDefinition(
    int SchemaVersion,
    string Id,
    string Version,
    string Name,
    string RecipeId,
    string RecipeVersion,
    IReadOnlyList<string> ModuleIds);

public sealed record DocumentVersion(string Version, long Revision);

public sealed record DocumentChange(
    long Sequence, string Kind, string Id, string Version, long Revision, bool Deleted, JsonElement? Document);

public sealed record SynchronizationPage(
    long NextCursor, long UpperBound, bool HasMore, IReadOnlyList<DocumentChange> Changes);

internal sealed record ValidatedDocument(string Id, string Version, string Json, RecipeDefinition? Recipe,
    SharedTemplateDefinition? Template);

internal static partial class SharedDocumentContracts
{
    public const int MaximumBodyBytes = 65_536;
    public const int MaximumSyncBytes = 262_144;
    public const int MaximumPageSize = 100;

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 32
    };

    public static bool IsId(string? value) => value is { Length: > 0 and <= 64 } && Identifier().IsMatch(value);

    public static bool IsVersion(string? value) => value is { Length: > 0 and <= 64 } && Version().IsMatch(value);

    public static ValidatedDocument Parse(string kind, byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        RejectDuplicates(document.RootElement);
        if (kind == "recipes")
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var recipe = RecipeLoader.Load(stream);
            if (!IsId(recipe.Id) || !IsVersion(recipe.Version) || !IsId(recipe.FrameworkId)
                || recipe.RequiredTools.Count > 16 || recipe.Variables.Count > 50
                || recipe.Modules.Count > 32 || recipe.Templates.Count > 100 || recipe.Steps.Count > 100)
            {
                throw new JsonException("La recette dépasse les limites du serveur.");
            }

            var json = System.Text.Encoding.UTF8.GetString(RecipeLoader.Serialize(recipe));
            CheckCanonicalSize(json);
            return new(recipe.Id, recipe.Version, json, recipe, null);
        }

        var template = document.RootElement.Deserialize<SharedTemplateDefinition>(JsonOptions)
            ?? throw new JsonException("Le modèle est vide.");
        if (template.SchemaVersion != 1 || !IsId(template.Id) || !IsVersion(template.Version)
            || !IsId(template.RecipeId) || !IsVersion(template.RecipeVersion)
            || string.IsNullOrWhiteSpace(template.Name) || template.Name.Length > 120
            || template.Name.Any(char.IsControl) || template.ModuleIds is null || template.ModuleIds.Count > 32
            || template.ModuleIds.Any(id => !IsId(id))
            || template.ModuleIds.Distinct(StringComparer.Ordinal).Count() != template.ModuleIds.Count)
        {
            throw new JsonException("Le modèle contient des champs invalides.");
        }

        var serialized = JsonSerializer.Serialize(template, JsonOptions);
        CheckCanonicalSize(serialized);
        return new(template.Id, template.Version, serialized, null, template);
    }

    private static void CheckCanonicalSize(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumBodyBytes)
        {
            throw new JsonException("La représentation canonique dépasse 65 536 octets.");
        }
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw new JsonException("Une propriété JSON est dupliquée.");
                }

                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RejectDuplicates(item);
            }
        }
    }

    [GeneratedRegex("\\A[a-z0-9]+(?:-[a-z0-9]+)*\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();

    [GeneratedRegex("\\A(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:-[a-z0-9]+(?:[.-][a-z0-9]+)*)?\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Version();
}
