namespace FrameForge.Core;

public sealed class RecipeCatalog
{
    private readonly IReadOnlyList<RecipeDefinition> recipes;

    private RecipeCatalog(IReadOnlyList<RecipeDefinition> recipes)
    {
        this.recipes = recipes;
    }

    public IReadOnlyList<RecipeDefinition> Recipes => recipes;

    public static RecipeCatalog LoadDirectory(string directoryPath, FrameworkCatalog frameworkCatalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        ArgumentNullException.ThrowIfNull(frameworkCatalog);

        var fullDirectoryPath = Path.GetFullPath(directoryPath);
        if (!Directory.Exists(fullDirectoryPath))
        {
            throw new DirectoryNotFoundException($"Le répertoire de recettes est introuvable : {fullDirectoryPath}");
        }

        var files = Directory.EnumerateFiles(fullDirectoryPath, "*.json", SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (files.Length == 0)
        {
            throw new InvalidDataException("Le répertoire ne contient aucune recette JSON.");
        }

        var recipes = new List<RecipeDefinition>(files.Length);
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Une recette ne peut pas être un lien symbolique : {Path.GetFileName(file)}.");
            }

            using var stream = File.OpenRead(file);
            var recipe = RecipeLoader.Load(stream);
            if (!identifiers.Add(recipe.Id))
            {
                throw new InvalidDataException($"Identifiant de recette dupliqué : « {recipe.Id} ».");
            }

            if (frameworkCatalog.FindById(recipe.FrameworkId) is null)
            {
                throw new InvalidDataException(
                    $"La recette « {recipe.Id} » référence un framework inconnu : « {recipe.FrameworkId} ».");
            }

            recipes.Add(recipe);
        }

        return new RecipeCatalog(Array.AsReadOnly(recipes.ToArray()));
    }

    public RecipeDefinition? FindById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return recipes.FirstOrDefault(recipe => string.Equals(recipe.Id, id, StringComparison.OrdinalIgnoreCase));
    }
}
