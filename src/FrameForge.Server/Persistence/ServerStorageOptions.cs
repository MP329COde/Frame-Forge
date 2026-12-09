using Microsoft.Data.Sqlite;

namespace FrameForge.Server.Persistence;

public sealed class ServerStorageOptions
{
    public const string DataDirectoryConfigurationKey = "FrameForge:DataDirectory";

    public string DataDirectory { get; }

    public string DatabasePath => Path.Combine(DataDirectory, "frameforge-server.db");

    internal string LockPath => Path.Combine(DataDirectory, ".initialization.lock");

    public string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        ForeignKeys = true,
        Pooling = false,
        DefaultTimeout = 30
    }.ToString();

    public ServerStorageOptions(string? configuredDirectory, string contentRootPath)
    {
        try
        {
            if (configuredDirectory is not null && string.IsNullOrWhiteSpace(configuredDirectory))
            {
                throw new ArgumentException("Le répertoire de données ne peut pas être vide.");
            }

            var localDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (configuredDirectory is null && string.IsNullOrWhiteSpace(localDirectory))
            {
                throw new ArgumentException("Le répertoire local de données est indisponible.");
            }

            DataDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(
                configuredDirectory ?? Path.Combine(localDirectory, "FrameForge", "server"), contentRootPath));
            if (Path.GetPathRoot(DataDirectory) == DataDirectory)
            {
                throw new ArgumentException("La racine du système ne peut pas servir de répertoire de données.");
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidOperationException(
                $"Le répertoire de données configuré dans {DataDirectoryConfigurationKey} est invalide.", exception);
        }
    }

    internal void PrepareDirectory()
    {
        ValidatePaths();
        Directory.CreateDirectory(DataDirectory);
        ValidatePaths();
    }

    internal void ValidatePaths()
    {
        for (var directory = new DirectoryInfo(DataDirectory); directory is not null; directory = directory.Parent)
        {
            RejectLink(directory.FullName);
        }

        foreach (var path in new[] { DatabasePath, DatabasePath + "-wal", DatabasePath + "-shm", DatabasePath + "-journal", LockPath })
        {
            RejectLink(path);
        }
    }

    private static void RejectLink(string path)
    {
        if (File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Le stockage du serveur ne peut pas utiliser de lien symbolique.");
            }
        }
    }
}
