namespace FrameForge.Core;

public sealed class RecipeCatalog
{
    private const string RecipeResourcePrefix = "FrameForge.Core.catalog.recipes.";

    private readonly IReadOnlyList<RecipeDefinition> recipes;

    private RecipeCatalog(IReadOnlyList<RecipeDefinition> recipes)
    {
        this.recipes = recipes;
    }

    public IReadOnlyList<RecipeDefinition> Recipes => recipes;

    public static RecipeCatalog LoadEmbedded()
    {
        var assembly = typeof(RecipeCatalog).Assembly;
        using var frameworkStream = assembly.GetManifestResourceStream("FrameForge.Core.catalog.frameworks.json")
            ?? throw new InvalidDataException("Le catalogue de frameworks intégré est introuvable.");
        var frameworkCatalog = FrameworkCatalog.Load(frameworkStream);
        var resourceNames = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(RecipeResourcePrefix, StringComparison.Ordinal)
                && name.EndsWith(".json", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (resourceNames.Length == 0)
        {
            throw new InvalidDataException("L’assembly ne contient aucune recette intégrée.");
        }

        var loadedRecipes = new List<RecipeDefinition>(resourceNames.Length);
        foreach (var resourceName in resourceNames)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidDataException($"La ressource de recette est introuvable : {resourceName}.");
            loadedRecipes.Add(RecipeLoader.Load(stream));
        }

        return Create(loadedRecipes, frameworkCatalog);
    }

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
        foreach (var file in files)
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Une recette ne peut pas être un lien symbolique : {Path.GetFileName(file)}.");
            }

            using var stream = File.OpenRead(file);
            recipes.Add(RecipeLoader.Load(stream));
        }

        return Create(recipes, frameworkCatalog);
    }

    public RecipeDefinition? FindById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return recipes.FirstOrDefault(recipe => string.Equals(recipe.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private static RecipeCatalog Create(
        IEnumerable<RecipeDefinition> loadedRecipes,
        FrameworkCatalog frameworkCatalog)
    {
        var recipes = new List<RecipeDefinition>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recipe in loadedRecipes)
        {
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
}
