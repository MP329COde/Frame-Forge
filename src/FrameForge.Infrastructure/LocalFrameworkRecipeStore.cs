using FrameForge.Core;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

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

    public IReadOnlyList<string> DescribeRemotePinPaths(RemoteRecipePin pin) =>
        [Path.Combine(RemotePinDirectory(pin.Id), $"{pin.Source.Id}.json"),
            Path.Combine(RemotePinDirectory(pin.Id), "provenance")];

    public string SaveRemotePin(RemoteRecipePin pin, RecipeDefinition recipe)
    {
        var contents = RecipeLoader.Serialize(recipe);
        ValidateRemotePin(pin, contents);
        var destination = RemotePinDirectory(pin.Id);
        var parent = Path.GetDirectoryName(destination)!;
        EnsurePathIsNotReparsePoint(parent, "Le stockage des épingles ne peut pas traverser un lien symbolique.");
        Directory.CreateDirectory(parent);
        EnsurePathIsNotReparsePoint(parent, "Le stockage des épingles ne peut pas traverser un lien symbolique.");
        using var lease = InstanceLease.Open(Path.Combine(parent, ".lock"));
        var receipt = JsonSerializer.SerializeToUtf8Bytes(pin);
        long totalBytes = contents.Length + receipt.Length;
        var directories = Directory.EnumerateDirectories(parent).Take(1001).ToArray();
        if (directories.Length >= 1000)
            throw new InvalidDataException("Le stockage distant Personnel est limité à 1 000 épingles.");
        foreach (var directory in directories)
        {
            EnsurePathIsNotReparsePoint(directory, "Une épingle ne peut pas être un lien symbolique.");
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                EnsurePathIsNotReparsePoint(file, "Une épingle ne peut pas contenir un lien symbolique.");
                totalBytes += new FileInfo(file).Length;
                if (totalBytes > 16 * 1024 * 1024)
                    throw new InvalidDataException("Le stockage distant Personnel est limité à 16 Mio.");
            }
        }
        var staging = Path.Combine(parent, ".pending-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            new LocalFrameworkRecipeStore(staging).Save(recipe);
            WriteWithoutOverwrite(Path.Combine(staging, "provenance"), receipt);
            EnsurePathIsNotReparsePoint(destination, "Une épingle ne peut pas être un lien symbolique.");
            Directory.Move(staging, destination);
            return pin.Id;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    public (RemoteRecipePin Pin, RecipeDefinition Recipe) ReadRemotePin(string id)
    {
        var directory = RemotePinDirectory(id);
        EnsurePathIsNotReparsePoint(directory, "Une épingle ne peut pas traverser un lien symbolique.");
        using var receipt = SafeLocalFile.OpenRead(Path.Combine(directory, "provenance"));
        if (receipt.Length is <= 0 or > 16_384) throw new InvalidDataException("Provenance locale invalide.");
        var bytes = new byte[(int)receipt.Length];
        receipt.ReadExactly(bytes);
        if (receipt.ReadByte() != -1) throw new InvalidDataException("Provenance modifiée pendant la lecture.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        RemoteRecipePolicy.RejectDuplicateProperties(document.RootElement);
        var pin = document.Deserialize<RemoteRecipePin>(new JsonSerializerOptions
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true
        }) ?? throw new InvalidDataException("Provenance locale absente.");
        if (pin.Source is null || pin.Id != id) throw new InvalidDataException("Épingle locale modifiée.");
        if (!bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(pin)))
            throw new InvalidDataException("Provenance locale modifiée.");
        if (pin.Source.Id is not { Length: > 0 and <= 64 }
            || !System.Text.RegularExpressions.Regex.IsMatch(pin.Source.Id, "\\A[a-z0-9]+(?:-[a-z0-9]+)*\\z"))
            throw new InvalidDataException("Identifiant de recette épinglée invalide.");
        var recipePath = Path.Combine(directory, $"{pin.Source.Id}.json");
        EnsurePathIsNotReparsePoint(recipePath, "Une recette épinglée ne peut pas être un lien symbolique.");
        using var stream = SafeLocalFile.OpenRead(recipePath);
        if (stream.Length is <= 0 or > 1_048_576) throw new InvalidDataException("Recette épinglée trop volumineuse.");
        var contents = new byte[(int)stream.Length];
        stream.ReadExactly(contents);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Recette épinglée modifiée pendant la lecture.");
        ValidateRemotePin(pin, contents);
        var recipe = RemoteRecipePolicy.LoadInline(Encoding.UTF8.GetString(contents));
        return (pin, recipe);
    }

    private string RemotePinDirectory(string id)
    {
        if (!RemoteRecipePolicy.IsHash(id)) throw new ArgumentException("Identifiant d’épingle SHA-256 invalide.");
        return Path.Combine(directoryPath, "remote-pins", id);
    }

    private static void ValidateRemotePin(RemoteRecipePin pin, byte[] contents)
    {
        if (pin.Source is null || !RemoteRecipePolicy.IsHash(pin.Source.DocumentSha256)
            || !RemoteRecipePolicy.IsHash(pin.RecipeSha256) || pin.Source.Revision <= 0
            || InstanceClient.ValidateUrl(pin.Source.Origin).AbsoluteUri != pin.Source.Origin
            || RemoteRecipePolicy.Hash(contents) != pin.RecipeSha256)
            throw new InvalidDataException("La recette épinglée ou sa provenance a changé.");
        var recipe = RemoteRecipePolicy.LoadInline(Encoding.UTF8.GetString(contents));
        if (recipe.Id != pin.Source.Id || recipe.Version != pin.Source.Version)
            throw new InvalidDataException("Identité de la recette épinglée incohérente.");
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
