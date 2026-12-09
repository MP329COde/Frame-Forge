using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed class LocalProjectTemplateStore
{
    private const int MaximumPresetBytes = 65_536;
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };
    private static readonly Lazy<RecipeCatalog> EmbeddedRecipes = new(RecipeCatalog.LoadEmbedded);
    private static readonly Lazy<ModuleCatalog> EmbeddedModules = new(ModuleCatalog.LoadEmbedded);
    private readonly string directoryPath;

    public LocalProjectTemplateStore(string? directoryPath = null)
    {
        this.directoryPath = Path.GetFullPath(directoryPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrameForge",
            "templates"));
    }

    public IReadOnlyList<ProjectTemplatePreset> List()
    {
        if (!Directory.Exists(directoryPath))
        {
            return [];
        }

        EnsureDirectoryIsSafe();
        var presets = Directory.EnumerateFiles(directoryPath, "*.json", SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .Select(ReadPreset)
            .OrderBy(preset => preset.Id, StringComparer.Ordinal)
            .ToArray();
        return Array.AsReadOnly(presets);
    }

    public ProjectTemplatePreset? FindById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return List().FirstOrDefault(preset =>
            string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public void Save(ProjectTemplatePreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        Validate(preset);
        EnsureDirectoryIsSafe(create: true);
        var path = GetPresetPath(preset.Id);
        WriteWithoutOverwrite(path, JsonSerializer.SerializeToUtf8Bytes(preset, SerializerOptions));
    }

    public bool Delete(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (!IsValidPresetId(id))
        {
            throw new ArgumentException("L’identifiant du modèle est invalide.", nameof(id));
        }

        if (!Directory.Exists(directoryPath))
        {
            return false;
        }

        EnsureDirectoryIsSafe();
        var path = GetPresetPath(id);
        if (!File.Exists(path))
        {
            return false;
        }

        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Un modèle local ne peut pas être un lien symbolique.");
        }

        File.Delete(path);
        return true;
    }

    public ProjectTemplatePreset Import(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var fullSourcePath = Path.GetFullPath(sourcePath);
        if ((File.GetAttributes(fullSourcePath) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Un modèle importé ne peut pas être un lien symbolique.");
        }

        var preset = ReadPreset(fullSourcePath);
        Save(preset);
        return preset;
    }

    public void Export(string id, string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var preset = FindById(id)
            ?? throw new FileNotFoundException($"Le modèle local « {id} » est introuvable.");
        var fullDestinationPath = Path.GetFullPath(destinationPath);
        var destinationDirectory = Path.GetDirectoryName(fullDestinationPath)
            ?? throw new ArgumentException("Le chemin d’export n’a pas de dossier parent.", nameof(destinationPath));
        if (!Directory.Exists(destinationDirectory))
        {
            throw new DirectoryNotFoundException($"Le dossier d’export n’existe pas : {destinationDirectory}");
        }

        if ((File.GetAttributes(destinationDirectory) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("Le dossier d’export ne peut pas être un lien symbolique.");
        }

        WriteWithoutOverwrite(fullDestinationPath, JsonSerializer.SerializeToUtf8Bytes(preset, SerializerOptions));
    }

    private ProjectTemplatePreset ReadPreset(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException($"Un modèle local ne peut pas être un lien symbolique : {Path.GetFileName(path)}.");
        }

        var fileInfo = new FileInfo(path);
        if (fileInfo.Length is <= 0 or > MaximumPresetBytes)
        {
            throw new InvalidDataException($"Le modèle « {Path.GetFileName(path)} » est vide ou dépasse la taille maximale.");
        }

        ProjectTemplatePreset preset;
        try
        {
            using var stream = File.OpenRead(path);
            preset = JsonSerializer.Deserialize<ProjectTemplatePreset>(stream, SerializerOptions)
                ?? throw new InvalidDataException("Le fichier ne contient aucun modèle.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Le modèle « {Path.GetFileName(path)} » n’est pas un JSON valide.", exception);
        }

        Validate(preset);
        return preset;
    }

    private static void Validate(ProjectTemplatePreset preset)
    {
        if (preset.SchemaVersion != ProjectTemplatePreset.CurrentSchemaVersion)
        {
            throw new InvalidDataException($"Version de schéma de modèle non prise en charge : {preset.SchemaVersion}.");
        }

        if (!IsValidPresetId(preset.Id)
            || string.IsNullOrWhiteSpace(preset.Name)
            || preset.Name.Length > 100
            || string.IsNullOrWhiteSpace(preset.RecipeId)
            || string.IsNullOrWhiteSpace(preset.RecipeVersion)
            || preset.ModuleIds is null
            || preset.ModuleIds.Any(string.IsNullOrWhiteSpace)
            || preset.ModuleIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != preset.ModuleIds.Count)
        {
            throw new InvalidDataException("Le modèle contient un identifiant, un nom ou une liste de modules invalide.");
        }

        var recipe = EmbeddedRecipes.Value.FindById(preset.RecipeId)
            ?? throw new InvalidDataException($"La recette « {preset.RecipeId} » n’existe pas dans le catalogue intégré.");
        if (!string.Equals(recipe.Version, preset.RecipeVersion, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"La version « {preset.RecipeVersion} » de la recette « {preset.RecipeId} » n’est pas disponible.");
        }

        var moduleCatalog = EmbeddedModules.Value;
        var outputDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        var plan = ProjectGenerationPlanner.CreatePlan(
            recipe.Id,
            "PresetValidation",
            outputDirectory,
            moduleCatalog,
            preset.ModuleIds);
        if (plan.ModuleIssues.Count > 0)
        {
            throw new InvalidDataException(string.Join(" ", plan.ModuleIssues.Select(issue => issue.Message)));
        }

        if (string.Equals(preset.Id, recipe.Id, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("L’identifiant d’un modèle local ne peut pas masquer celui d’une recette intégrée.");
        }
    }

    private void EnsureDirectoryIsSafe(bool create = false)
    {
        if (create)
        {
            Directory.CreateDirectory(directoryPath);
        }

        if (!Directory.Exists(directoryPath))
        {
            throw new DirectoryNotFoundException($"Le dossier des modèles locaux n’existe pas : {directoryPath}");
        }

        if ((File.GetAttributes(directoryPath) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("Le dossier des modèles locaux ne peut pas être un lien symbolique.");
        }
    }

    private string GetPresetPath(string id) =>
        Path.Combine(directoryPath, $"{id}.json");

    private static bool IsValidPresetId(string? id) =>
        !string.IsNullOrWhiteSpace(id)
            && Regex.IsMatch(id, @"^[a-z0-9][a-z0-9-]{0,62}$", RegexOptions.CultureInvariant);

    private static void WriteWithoutOverwrite(string path, byte[] contents)
    {
        if (contents.Length > MaximumPresetBytes)
        {
            throw new InvalidDataException("Le modèle dépasse la taille maximale autorisée.");
        }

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
