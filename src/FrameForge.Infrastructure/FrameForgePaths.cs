namespace FrameForge.Infrastructure;

/// <summary>Point d'entrée unique de résolution du dossier de données local de FrameForge.</summary>
public static class FrameForgePaths
{
    public const string DataDirectoryVariable = "FRAMEFORGE_DATA_DIR";

    /// <summary>Dossier de données : <c>FRAMEFORGE_DATA_DIR</c> s'il est défini, sinon le dossier utilisateur du système.</summary>
    public static string DataDirectory => Resolve(Environment.GetEnvironmentVariable(DataDirectoryVariable));

    public static string Combine(params string[] segments) => Path.Combine([DataDirectory, .. segments]);

    public static string Resolve(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured))
            {
                throw new InvalidOperationException($"{DataDirectoryVariable} doit être un chemin absolu.");
            }

            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
            if (Path.GetPathRoot(full) == full)
            {
                throw new InvalidOperationException($"{DataDirectoryVariable} ne peut pas désigner la racine du système.");
            }

            return full;
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
        {
            throw new InvalidOperationException("Le dossier local de données est indisponible.");
        }

        return Path.Combine(local, "FrameForge");
    }
}
