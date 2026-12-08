using System.Text.Json;

namespace FrameForge.Desktop.Services;

public sealed record RecentProject(
    string ProjectName,
    string TemplateId,
    string ProjectPath,
    DateTimeOffset GeneratedAt);

public sealed record LocalPreferences
{
    public LocalPreferences(
        string theme,
        IReadOnlyList<string> favoriteFrameworkIds,
        IReadOnlyList<RecentProject>? recentProjects = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(favoriteFrameworkIds);

        if (favoriteFrameworkIds.Any(id => id is null))
        {
            throw new ArgumentException("Favorite framework IDs cannot contain null values.", nameof(favoriteFrameworkIds));
        }

        if (recentProjects?.Any(project => project is null) == true)
        {
            throw new ArgumentException("Recent projects cannot contain null values.", nameof(recentProjects));
        }

        Theme = theme;
        FavoriteFrameworkIds = Array.AsReadOnly(favoriteFrameworkIds.ToArray());
        RecentProjects = Array.AsReadOnly(recentProjects?.ToArray() ?? []);
    }

    public string Theme { get; }

    public IReadOnlyList<string> FavoriteFrameworkIds { get; }

    public IReadOnlyList<RecentProject> RecentProjects { get; }
}

public sealed class LocalPreferencesStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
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
                || storedPreferences.FavoriteFrameworkIds.Any(id => id is null)
                || storedPreferences.RecentProjects?.Any(project =>
                    project is null
                    || string.IsNullOrWhiteSpace(project.ProjectName)
                    || string.IsNullOrWhiteSpace(project.TemplateId)
                    || !Path.IsPathFullyQualified(project.ProjectPath)) == true)
            {
                throw new JsonException("The preferences file does not contain valid theme, favorites, and recent projects.");
            }

            return new LocalPreferences(
                storedPreferences.Theme,
                storedPreferences.FavoriteFrameworkIds.Select(id => id!).ToArray(),
                storedPreferences.RecentProjects?.Select(project => project!).ToArray());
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
                // Retain legacy records only until SQLite has successfully imported them.
                var storedPreferences = new
                {
                    preferences.Theme,
                    preferences.FavoriteFrameworkIds,
                    RecentProjects = preferences.RecentProjects.Count > 0 ? preferences.RecentProjects : null
                };
                await JsonSerializer.SerializeAsync(stream, storedPreferences, JsonOptions, cancellationToken);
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

        public List<RecentProject?>? RecentProjects { get; init; }
    }
}
