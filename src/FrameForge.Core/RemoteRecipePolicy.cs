using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FrameForge.Core;

public sealed record RemoteRecipeSource(
    string Origin, string Id, string Version, long Revision, string DocumentSha256);

public sealed record RemoteRecipePin(RemoteRecipeSource Source, string RecipeSha256)
{
    public string Id => RemoteRecipePolicy.Hash(JsonSerializer.SerializeToUtf8Bytes(Source));
}

public static class RemoteRecipePolicy
{
    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static bool IsHash(string value) =>
        value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new JsonException("Propriété JSON dupliquée.");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) RejectDuplicateProperties(item);
        }
    }

    public static RecipeDefinition LoadInline(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json), writable: false);
        var recipe = RecipeLoader.Load(stream);
        if (recipe.Generator is not DeclarativeFilesGenerator
            || recipe.RequiredTools.Count != 0 || recipe.Modules.Count != 0 || recipe.Templates.Count != 0
            || recipe.Steps.Count == 0 || recipe.Steps.Any(step => step is not CreateFileRecipeStep)
            || recipe.Variables.Any(variable => variable.Id != "projectName" || variable.Secret)
            || recipe.Options is { } options && (options.AllowInitializeGit
                || options.Architectures.Count != 0 || options.Licenses.Count != 0))
        {
            throw new InvalidDataException(
                "Recette distante refusée : seuls les fichiers texte inline, sans outil, module, gabarit externe ni processus, et la variable projectName sont autorisés.");
        }
        if (RecipeCatalog.LoadEmbedded().FindById(recipe.Id) is not null
            || FrameworkCatalog.LoadEmbedded().FindById(recipe.Id) is not null)
            throw new InvalidDataException("Une recette distante ne peut pas masquer un identifiant intégré.");
        return recipe;
    }

    public static ProjectGenerationPlan CreatePlan(RecipeDefinition recipe, string projectName, string outputDirectory)
    {
        recipe = LoadInline(Encoding.UTF8.GetString(RecipeLoader.Serialize(recipe)));
        var plan = ProjectGenerationPlanner.CreatePlan(recipe, projectName, outputDirectory);
        if (!plan.IsExecutable || plan.Commands.Count != 0 || plan.Tools.Count != 0
            || plan.Files.Count != recipe.Steps.Count + 1
            || plan.RequiresNetwork || plan.Modules.Count != 0 || plan.Packages.Count != 0
            || plan.Files.Any(file => file.Path != "frameforge.json"
                && (file.Content is null || file.Action != PlannedFileAction.Create)))
            throw new InvalidDataException("La recette distante ne peut pas être intégralement planifiée sans exécution.");
        foreach (var file in plan.Files)
        {
            if (FrameworkRecipeBuilder.ValidateRelativeFilePath(file.Path).Length != 0)
                throw new InvalidDataException("Chemin de fichier distant non portable ou dangereux.");
        }
        return plan;
    }

    public static IReadOnlyList<PlannedFile> CompleteFiles(ProjectGenerationPlan plan)
    {
        var manifest = new FrameForgeProjectManifest(1, plan.TemplateId, plan.RecipeVersion, [],
            plan.Variables.Where(variable => variable.IsProvided && variable.Value is not null)
                .ToDictionary(variable => variable.Definition.Id, variable => variable.Value!), plan.Options);
        var content = JsonSerializer.Serialize(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true
        });
        return plan.Files.Select(file => file.Path == "frameforge.json" ? file with { Content = content } : file).ToArray();
    }
}
