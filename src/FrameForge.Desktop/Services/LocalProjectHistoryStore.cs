using System.Globalization;
using Microsoft.Data.Sqlite;

namespace FrameForge.Desktop.Services;

public interface IProjectHistoryStore
{
    public Task<IReadOnlyList<RecentProject>> LoadAsync(
        IReadOnlyList<RecentProject>? legacyProjects,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<RecentProject>> RecordAsync(
        RecentProject project,
        CancellationToken cancellationToken = default);

    public Task<IReadOnlyList<RecentProject>> RemoveAsync(
        string projectPath,
        CancellationToken cancellationToken = default);
}

public sealed class ProjectHistoryException(string message, Exception innerException)
    : Exception(message, innerException);

public sealed class LocalProjectHistoryStore : IProjectHistoryStore
{
    private const int ProjectLimit = 10;
    private readonly string filePath;

    public LocalProjectHistoryStore(string? filePath = null)
    {
        this.filePath = Path.GetFullPath(filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrameForge",
            "history.db"));
    }

    public Task<IReadOnlyList<RecentProject>> LoadAsync(
        IReadOnlyList<RecentProject>? legacyProjects,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync((connection, transaction) =>
        {
            Execute(connection, transaction, """
                CREATE TABLE IF NOT EXISTS recent_projects (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    path_key TEXT NOT NULL UNIQUE,
                    project_name TEXT NOT NULL,
                    template_id TEXT NOT NULL,
                    project_path TEXT NOT NULL,
                    generated_at TEXT NOT NULL
                );
                CREATE TABLE IF NOT EXISTS history_metadata (
                    key TEXT PRIMARY KEY,
                    value INTEGER NOT NULL
                );
                """);

            if (!HasMigrated(connection, transaction))
            {
                if (legacyProjects is null)
                {
                    throw new InvalidDataException(
                        "Les préférences JSON doivent être lisibles avant de migrer l’historique.");
                }

                // Import oldest first so the newest duplicate wins, including timestamp ties.
                foreach (var project in legacyProjects.Reverse().OrderBy(project => project.GeneratedAt))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Insert(connection, transaction, project);
                }

                Trim(connection, transaction);
                Execute(connection, transaction,
                    "INSERT INTO history_metadata (key, value) VALUES ('legacy_migrated', 1);");
            }
        }, cancellationToken);

    public Task<IReadOnlyList<RecentProject>> RecordAsync(
        RecentProject project,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync((connection, transaction) =>
        {
            // A failed migration must never be bypassed by recording a new generation.
            if (!HasMigrated(connection, transaction))
            {
                throw new InvalidDataException("La migration de l’historique doit d’abord réussir.");
            }

            Insert(connection, transaction, project);
            Trim(connection, transaction);
        }, cancellationToken);

    public Task<IReadOnlyList<RecentProject>> RemoveAsync(
        string projectPath,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync((connection, transaction) =>
        {
            if (!HasMigrated(connection, transaction))
            {
                throw new InvalidDataException("La migration de l’historique doit d’abord réussir.");
            }

            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM recent_projects WHERE path_key = $key;";
            command.Parameters.AddWithValue("$key", GetPathKey(projectPath));
            command.ExecuteNonQuery();
        }, cancellationToken);

    private Task<IReadOnlyList<RecentProject>> ExecuteAsync(
        Action<SqliteConnection, SqliteTransaction> operation,
        CancellationToken cancellationToken)
    {
        // Microsoft.Data.Sqlite performs SQLite I/O synchronously; keep it off the UI thread.
        return Task.Run<IReadOnlyList<RecentProject>>(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
                using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = filePath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false,
                    DefaultTimeout = 2
                }.ToString());
                connection.Open();
                using var transaction = connection.BeginTransaction();
                operation(connection, transaction);
                var projects = Read(connection, transaction);
                cancellationToken.ThrowIfCancellationRequested();
                transaction.Commit();
                return projects;
            }
            catch (Exception exception) when (exception is SqliteException or InvalidDataException
                or IOException or UnauthorizedAccessException or ArgumentException
                or FormatException or InvalidOperationException or OverflowException)
            {
                throw new ProjectHistoryException(exception.Message, exception);
            }
        }, cancellationToken);
    }

    private static bool HasMigrated(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT value FROM history_metadata WHERE key = 'legacy_migrated';";
        return command.ExecuteScalar() is long value && value == 1;
    }

    private static void Validate(RecentProject project)
    {
        if (string.IsNullOrWhiteSpace(project.ProjectName)
            || string.IsNullOrWhiteSpace(project.TemplateId)
            || !Path.IsPathFullyQualified(project.ProjectPath))
        {
            throw new InvalidDataException("Le projet récent contient des données invalides.");
        }
    }

    private static void Insert(
        SqliteConnection connection,
        SqliteTransaction transaction,
        RecentProject project)
    {
        Validate(project);

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM recent_projects WHERE path_key = $key;
            INSERT INTO recent_projects
                (path_key, project_name, template_id, project_path, generated_at)
            VALUES ($key, $name, $template, $path, $generated);
            """;
        command.Parameters.AddWithValue("$key", GetPathKey(project.ProjectPath));
        command.Parameters.AddWithValue("$name", project.ProjectName);
        command.Parameters.AddWithValue("$template", project.TemplateId);
        command.Parameters.AddWithValue("$path", project.ProjectPath);
        command.Parameters.AddWithValue("$generated", project.GeneratedAt.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    private static string GetPathKey(string projectPath)
    {
        if (!Path.IsPathFullyQualified(projectPath))
        {
            throw new InvalidDataException("Le chemin du projet doit être absolu.");
        }

        var pathKey = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectPath));
        return OperatingSystem.IsWindows() ? pathKey.ToUpperInvariant() : pathKey;
    }

    private static void Trim(SqliteConnection connection, SqliteTransaction transaction) =>
        Execute(connection, transaction, $"""
            DELETE FROM recent_projects WHERE id NOT IN (
                SELECT id FROM recent_projects ORDER BY id DESC LIMIT {ProjectLimit}
            );
            """);

    private static IReadOnlyList<RecentProject> Read(
        SqliteConnection connection,
        SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT project_name, template_id, project_path, generated_at
            FROM recent_projects ORDER BY id DESC;
            """;
        using var reader = command.ExecuteReader();
        var projects = new List<RecentProject>();
        while (reader.Read())
        {
            var project = new RecentProject(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                DateTimeOffset.ParseExact(reader.GetString(3), "O", CultureInfo.InvariantCulture));
            Validate(project);
            projects.Add(project);
        }

        return projects.AsReadOnly();
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
