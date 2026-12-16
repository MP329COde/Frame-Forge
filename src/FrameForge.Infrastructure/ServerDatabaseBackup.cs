using Microsoft.Data.Sqlite;

namespace FrameForge.Infrastructure;

public static class ServerDatabaseBackup
{
    public static void Copy(string sourcePath, string destinationPath)
    {
        var source = Path.GetFullPath(sourcePath);
        var destination = Path.GetFullPath(destinationPath);
        ValidatePath(source);
        ValidatePath(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
        {
            if (string.Equals(destination, source + suffix, comparison)
                || string.Equals(source, destination + suffix, comparison))
            {
                throw new IOException("La source et la destination SQLite doivent être distinctes.");
            }
        }

        if (!File.Exists(source))
        {
            throw new IOException("La base source est introuvable.");
        }

        if (!Directory.Exists(Path.GetDirectoryName(destination)))
        {
            throw new IOException("Le répertoire de destination doit exister.");
        }

        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
        {
            if (File.Exists(destination + suffix) || Directory.Exists(destination + suffix)
                || new FileInfo(destination + suffix).LinkTarget is not null)
            {
                throw new IOException("La destination ou un fichier SQLite associé existe déjà.");
            }
        }

        using var sourceConnection = Open(source, SqliteOpenMode.ReadOnly);
        var created = false;
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (new FileStream(destination, options))
            {
                created = true;
            }

            using (var destinationConnection = Open(destination, SqliteOpenMode.ReadWrite))
            {
                sourceConnection.BackupDatabase(destinationConnection);
                using var check = destinationConnection.CreateCommand();
                check.CommandText = "PRAGMA journal_mode=DELETE";
                if (!string.Equals(check.ExecuteScalar() as string, "delete", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Impossible de finaliser la sauvegarde SQLite.");
                }

                check.CommandText = "PRAGMA integrity_check";
                if (!string.Equals(check.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("La sauvegarde SQLite est corrompue.");
                }

                check.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsHistory'";
                if (Convert.ToInt64(check.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) != 1)
                {
                    throw new InvalidDataException("La source n'est pas une base serveur FrameForge migrée.");
                }

                check.CommandText = """
                    SELECT count(*) FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = '20261209141319_InitialServerCatalog'
                    """;
                if (Convert.ToInt64(check.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) != 1)
                {
                    throw new InvalidDataException("La migration initiale du serveur FrameForge est absente.");
                }

                check.CommandText = """
                    SELECT count(*) FROM sqlite_master
                    WHERE type = 'table' AND name IN ('CatalogImports', 'Frameworks', 'Recipes')
                    """;
                if (Convert.ToInt64(check.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) != 3)
                {
                    throw new InvalidDataException("Les tables fondamentales du serveur FrameForge sont absentes.");
                }
            }
        }
        catch
        {
            if (created)
            {
                File.Delete(destination);
            }

            throw;
        }
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
            DefaultTimeout = 30
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void ValidatePath(string path)
    {
        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
        {
            RejectLink(path + suffix);
        }

        for (var directory = new DirectoryInfo(Path.GetDirectoryName(path)!); directory is not null; directory = directory.Parent)
        {
            RejectLink(directory.FullName);
        }
    }

    private static void RejectLink(string path)
    {
        if (new FileInfo(path).LinkTarget is not null
            || ((File.Exists(path) || Directory.Exists(path))
                && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
        {
            throw new IOException("Les liens symboliques sont interdits pour la sauvegarde et la restauration.");
        }
    }
}
