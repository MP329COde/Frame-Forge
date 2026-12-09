using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed class LocalFrameworkRecipeStore
{
    private readonly string directoryPath;

    public LocalFrameworkRecipeStore(string? directoryPath = null)
    {
        this.directoryPath = Path.GetFullPath(directoryPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrameForge",
            "recipes"));
    }

    public string Save(RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var contents = RecipeLoader.Serialize(recipe);
        EnsurePathIsNotReparsePoint(directoryPath, "Le dossier des recettes locales ne peut pas traverser un lien symbolique.");
        if (Directory.Exists(directoryPath))
        {
            EnsureDirectoryIsSafe();
            if (FindById(recipe.Id) is not null)
            {
                throw new IOException($"Une recette portant l’identifiant « {recipe.Id} » existe déjà.");
            }
        }

        Directory.CreateDirectory(directoryPath);
        EnsureDirectoryIsSafe();
        var path = Path.Combine(directoryPath, $"{recipe.Id}.json");
        WriteWithoutOverwrite(path, contents);
        return path;
    }

    public bool ContainsRecipeId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return FindById(id) is not null;
    }

    public IReadOnlyList<RecipeDefinition> List()
    {
        EnsurePathIsNotReparsePoint(directoryPath, "Le dossier des recettes locales ne peut pas traverser un lien symbolique.");
        if (!Directory.Exists(directoryPath))
        {
            return [];
        }

        EnsureDirectoryIsSafe();
        var recipes = EnumerateRecipes().Take(1001).ToArray();
        if (recipes.Length > 1000
            || recipes.Select(recipe => recipe.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != recipes.Length)
        {
            throw new InvalidDataException("Le catalogue de recettes locales dépasse 1 000 entrées ou contient des identifiants dupliqués.");
        }

        return recipes.OrderBy(recipe => recipe.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public RecipeDefinition? FindById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (!Directory.Exists(directoryPath))
        {
            return null;
        }

        EnsureDirectoryIsSafe();
        var matches = List()
            .Where(recipe => string.Equals(recipe.Id, id, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();
        if (matches.Length > 1)
        {
            throw new InvalidDataException($"L’identifiant de recette local « {id} » est dupliqué.");
        }

        return matches.SingleOrDefault();
    }

    public void Export(RecipeDefinition recipe, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var contents = RecipeLoader.Serialize(recipe);
        if (!Path.IsPathFullyQualified(destinationPath))
        {
            throw new ArgumentException("Le chemin d’export doit être un chemin local absolu.", nameof(destinationPath));
        }

        var fullPath = Path.GetFullPath(destinationPath);
        if (!string.Equals(Path.GetExtension(fullPath), ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Le fichier d’export doit utiliser l’extension .json.", nameof(destinationPath));
        }

        if (Directory.Exists(fullPath))
        {
            throw new IOException("Le chemin d’export désigne un dossier, pas un fichier JSON.");
        }

        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("Le chemin d’export n’a pas de dossier parent.", nameof(destinationPath));
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"Le dossier d’export n’existe pas : {directory}");
        }

        EnsurePathIsNotReparsePoint(directory, "Le dossier d’export ne peut pas être un lien symbolique.");
        if (File.Exists(fullPath))
        {
            EnsurePathIsNotReparsePoint(fullPath, "Le fichier d’export ne peut pas être un lien symbolique.");
        }

        WriteWithoutOverwrite(fullPath, contents);
    }

    private IEnumerable<RecipeDefinition> EnumerateRecipes()
    {
        long totalBytes = 0;
        foreach (var path in Directory.EnumerateFiles(directoryPath, "*", SearchOption.TopDirectoryOnly)
            .Where(path => string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)))
        {
            EnsurePathIsNotReparsePoint(path, $"Une recette locale ne peut pas être un lien symbolique : {Path.GetFileName(path)}.");
            var fileInfo = new FileInfo(path);
            if (fileInfo.Length is <= 0 or > 1_048_576)
            {
                throw new InvalidDataException($"La recette locale « {Path.GetFileName(path)} » est vide ou trop volumineuse.");
            }
            totalBytes += fileInfo.Length;
            if (totalBytes > 16 * 1024 * 1024)
            {
                throw new InvalidDataException("Le catalogue de recettes locales dépasse 16 Mio.");
            }

            using var stream = File.OpenRead(path);
            yield return RecipeLoader.Load(stream);
        }
    }

    private void EnsureDirectoryIsSafe()
    {
        if (!Directory.Exists(directoryPath))
        {
            throw new DirectoryNotFoundException($"Le dossier des recettes locales n’existe pas : {directoryPath}");
        }

        EnsurePathIsNotReparsePoint(directoryPath, "Le dossier des recettes locales ne peut pas être un lien symbolique.");
    }

    private static void EnsurePathIsNotReparsePoint(string path, string errorMessage)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException(errorMessage);
                }
            }
            catch (FileNotFoundException)
            {
            }
            catch (DirectoryNotFoundException)
            {
            }
        }
    }

    private static void WriteWithoutOverwrite(string path, byte[] contents)
    {
        var created = false;
        try
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            stream.Write(contents);
            stream.Flush(flushToDisk: true);
        }
        catch
        {
            if (created && File.Exists(path))
            {
                File.Delete(path);
            }

            throw;
        }
    }
}
