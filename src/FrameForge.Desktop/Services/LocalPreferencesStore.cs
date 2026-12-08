using System.Text.Json;

namespace FrameForge.Desktop.Services;

public sealed record LocalPreferences
{
    public LocalPreferences(string theme, IReadOnlyList<string> favoriteFrameworkIds)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(favoriteFrameworkIds);

        if (favoriteFrameworkIds.Any(id => id is null))
        {
            throw new ArgumentException("Favorite framework IDs cannot contain null values.", nameof(favoriteFrameworkIds));
        }

        Theme = theme;
        FavoriteFrameworkIds = Array.AsReadOnly(favoriteFrameworkIds.ToArray());
    }

    public string Theme { get; }

    public IReadOnlyList<string> FavoriteFrameworkIds { get; }
}

public sealed class LocalPreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string filePath;

    public LocalPreferencesStore(string? filePath = null)
    {
        var defaultDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        this.filePath = Path.GetFullPath(filePath ?? Path.Combine(defaultDirectory, "FrameForge", "preferences.json"));
    }

    public async Task<LocalPreferences> LoadAsync(CancellationToken cancellationToken = default)
    {
        FileStream stream;
        try
        {
            stream = File.OpenRead(filePath);
        }
        catch (FileNotFoundException)
        {
            return CreateDefaults();
        }
        catch (DirectoryNotFoundException)
        {
            return CreateDefaults();
        }

        await using (stream)
        {
            var storedPreferences = await JsonSerializer.DeserializeAsync<StoredPreferences>(
                stream,
                JsonOptions,
                cancellationToken);

            if (storedPreferences?.Theme is null || storedPreferences.FavoriteFrameworkIds is null
                || storedPreferences.FavoriteFrameworkIds.Any(id => id is null))
            {
                throw new JsonException("The preferences file does not contain valid theme and favorite framework IDs.");
            }

            return new LocalPreferences(
                storedPreferences.Theme,
                storedPreferences.FavoriteFrameworkIds.Select(id => id!).ToArray());
        }
    }

    public async Task SaveAsync(
        LocalPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var directory = Path.GetDirectoryName(filePath)!;
        Directory.CreateDirectory(directory);

        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(filePath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, preferences, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static LocalPreferences CreateDefaults() => new("Sombre", Array.Empty<string>());

    private sealed class StoredPreferences
    {
        public StoredPreferences()
        {
        }

        public string? Theme { get; init; }

        public List<string?>? FavoriteFrameworkIds { get; init; }
    }
}
