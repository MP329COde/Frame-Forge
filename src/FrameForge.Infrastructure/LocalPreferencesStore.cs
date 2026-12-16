using System.Text.Json;

namespace FrameForge.Infrastructure;

public sealed record LocalPreferences
{
    public LocalPreferences(
        string theme,
        IReadOnlyList<string> favoriteFrameworkIds,
        IReadOnlyList<RecentProject>? recentProjects = null,
        string density = "Confortable",
        bool? sidebarCollapsed = null,
        string startPage = "Accueil",
        bool notificationsEnabled = true,
        bool systemTrayEnabled = false,
        string? editorId = null,
        string? terminalId = null,
        string textScale = "100 %",
        bool reduceMotion = false,
        IReadOnlyList<string>? hiddenLayoutItems = null,
        string accentColor = "Braise",
        string cornerStyle = "Doux",
        string sidebarPosition = "Gauche",
        string animationStyle = "Expressives")
    {
        ArgumentNullException.ThrowIfNull(textScale);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(favoriteFrameworkIds);
        ArgumentNullException.ThrowIfNull(density);
        ArgumentNullException.ThrowIfNull(startPage);

        if (favoriteFrameworkIds.Any(id => id is null))
        {
            throw new ArgumentException("Favorite framework IDs cannot contain null values.", nameof(favoriteFrameworkIds));
        }

        if (recentProjects?.Any(project => project is null) == true)
        {
            throw new ArgumentException("Recent projects cannot contain null values.", nameof(recentProjects));
        }

        ArgumentNullException.ThrowIfNull(accentColor);
        ArgumentNullException.ThrowIfNull(cornerStyle);
        ArgumentNullException.ThrowIfNull(sidebarPosition);
        ArgumentNullException.ThrowIfNull(animationStyle);

        AccentColor = accentColor;
        CornerStyle = cornerStyle;
        SidebarPosition = sidebarPosition;
        AnimationStyle = animationStyle;
        Theme = theme;
        FavoriteFrameworkIds = Array.AsReadOnly(favoriteFrameworkIds.ToArray());
        RecentProjects = Array.AsReadOnly(recentProjects?.ToArray() ?? []);
        Density = density;
        SidebarCollapsed = sidebarCollapsed;
        StartPage = startPage;
        NotificationsEnabled = notificationsEnabled;
        SystemTrayEnabled = systemTrayEnabled;
        EditorId = editorId;
        TerminalId = terminalId;
        TextScale = textScale;
        ReduceMotion = reduceMotion;
        HiddenLayoutItems = Array.AsReadOnly(
            hiddenLayoutItems?.Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.Ordinal).ToArray() ?? []);
    }

    public string Theme { get; }

    public IReadOnlyList<string> FavoriteFrameworkIds { get; }

    public IReadOnlyList<RecentProject> RecentProjects { get; }

    public string Density { get; }

    public bool? SidebarCollapsed { get; }

    public string StartPage { get; }

    public bool NotificationsEnabled { get; }

    public bool SystemTrayEnabled { get; }

    public string? EditorId { get; }

    public string? TerminalId { get; }

    public string TextScale { get; }

    public bool ReduceMotion { get; }

    /// <summary>Clés des éléments facultatifs de l'interface que l'utilisateur a masqués.</summary>
    public IReadOnlyList<string> HiddenLayoutItems { get; }

    public string AccentColor { get; }

    public string CornerStyle { get; }

    public string SidebarPosition { get; }

    public string AnimationStyle { get; }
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
        this.filePath = Path.GetFullPath(filePath ?? FrameForgePaths.Combine("preferences.json"));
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
                storedPreferences.RecentProjects?.Select(project => project!).ToArray(),
                storedPreferences.Density ?? "Confortable",
                storedPreferences.SidebarCollapsed,
                storedPreferences.StartPage ?? "Accueil",
                storedPreferences.NotificationsEnabled ?? true,
                storedPreferences.SystemTrayEnabled ?? false,
                storedPreferences.EditorId,
                storedPreferences.TerminalId,
                storedPreferences.TextScale ?? "100 %",
                storedPreferences.ReduceMotion ?? false,
                storedPreferences.HiddenLayoutItems?.OfType<string>().ToArray(),
                storedPreferences.AccentColor ?? "Braise",
                storedPreferences.CornerStyle ?? "Doux",
                storedPreferences.SidebarPosition ?? "Gauche",
                storedPreferences.AnimationStyle ?? "Expressives");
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
                    Density = preferences.Density == "Confortable" ? null : preferences.Density,
                    preferences.SidebarCollapsed,
                    StartPage = preferences.StartPage == "Accueil" ? null : preferences.StartPage,
                    NotificationsEnabled = preferences.NotificationsEnabled
                        ? (bool?)null
                        : preferences.NotificationsEnabled,
                    SystemTrayEnabled = preferences.SystemTrayEnabled ? (bool?)true : null,
                    preferences.EditorId,
                    preferences.TerminalId,
                    TextScale = preferences.TextScale == "100 %" ? null : preferences.TextScale,
                    ReduceMotion = preferences.ReduceMotion ? (bool?)true : null,
                    HiddenLayoutItems = preferences.HiddenLayoutItems.Count > 0 ? preferences.HiddenLayoutItems : null,
                    AccentColor = preferences.AccentColor == "Braise" ? null : preferences.AccentColor,
                    CornerStyle = preferences.CornerStyle == "Doux" ? null : preferences.CornerStyle,
                    SidebarPosition = preferences.SidebarPosition == "Gauche" ? null : preferences.SidebarPosition,
                    AnimationStyle = preferences.AnimationStyle == "Expressives" ? null : preferences.AnimationStyle,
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

    public async Task ExportConfigurationAsync(
        string destinationPath,
        LocalPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(preferences);

        if (!Path.IsPathFullyQualified(destinationPath))
        {
            throw new ArgumentException("La destination d’export doit être un chemin absolu.", nameof(destinationPath));
        }

        var fullPath = Path.GetFullPath(destinationPath);
        if (!string.Equals(Path.GetExtension(fullPath), ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Le fichier de configuration doit utiliser l’extension .json.", nameof(destinationPath));
        }
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("La destination d’export est invalide.", nameof(destinationPath));
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException("Le dossier d’export choisi n’existe pas.");
        }

        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            if (current.LinkTarget is not null || (current.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Le dossier d’export ne peut pas traverser de lien symbolique.");
            }
        }
        var destination = new FileInfo(fullPath);
        if (destination.LinkTarget is not null
            || (destination.Exists && (destination.Attributes & FileAttributes.ReparsePoint) != 0))
        {
            throw new IOException("La destination d’export ne peut pas être un lien symbolique.");
        }
        var configuration = new
        {
            preferences.Theme,
            preferences.Density,
            preferences.SidebarCollapsed,
            preferences.StartPage,
            preferences.NotificationsEnabled,
            preferences.SystemTrayEnabled,
            preferences.EditorId,
            preferences.TerminalId,
            preferences.TextScale,
            preferences.ReduceMotion,
            preferences.HiddenLayoutItems,
            preferences.AccentColor,
            preferences.CornerStyle,
            preferences.SidebarPosition,
            preferences.AnimationStyle,
            preferences.FavoriteFrameworkIds
        };
        cancellationToken.ThrowIfCancellationRequested();
        var created = false;
        try
        {
            await using var stream = new FileStream(
                fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 4096, useAsync: true);
            created = true;
            await JsonSerializer.SerializeAsync(stream, configuration, JsonOptions, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }
        catch
        {
            if (created)
            {
                File.Delete(fullPath);
            }
            throw;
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

        public string? Density { get; init; }

        public bool? SidebarCollapsed { get; init; }

        public string? StartPage { get; init; }

        public bool? NotificationsEnabled { get; init; }

        public bool? SystemTrayEnabled { get; init; }

        public string? EditorId { get; init; }

        public string? TerminalId { get; init; }

        public string? TextScale { get; init; }

        public bool? ReduceMotion { get; init; }

        public List<string?>? HiddenLayoutItems { get; init; }

        public string? AccentColor { get; init; }

        public string? CornerStyle { get; init; }

        public string? SidebarPosition { get; init; }

        public string? AnimationStyle { get; init; }
    }
}
