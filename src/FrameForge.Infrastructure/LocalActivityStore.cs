using System.Globalization;
using Microsoft.Data.Sqlite;

namespace FrameForge.Infrastructure;

public enum ActivityEventKind
{
    Started = 0,
    Completed = 1,
    Failed = 2,
    Cancelled = 3
}

public enum ActivityFilter
{
    All,
    Started,
    Completed,
    Failed,
    Cancelled
}

public sealed record ActivityEvent(Guid OperationId, ActivityEventKind Kind, DateTimeOffset OccurredAt);

public sealed record ActivityPage(
    IReadOnlyList<ActivityEvent> Items,
    int TotalCount,
    int PageIndex,
    int PageSize,
    int TotalEventCount = 0)
{
    public int PageCount => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}

public interface IActivityStore
{
    public Task RecordAsync(ActivityEvent activityEvent, CancellationToken cancellationToken = default);

    public Task<ActivityPage> LoadPageAsync(
        ActivityFilter filter,
        int pageIndex,
        int pageSize,
        CancellationToken cancellationToken = default);

    public Task ClearAsync(CancellationToken cancellationToken = default);
}

public sealed class ActivityStoreException(string message, Exception innerException)
    : Exception(message, innerException);

public sealed class LocalActivityStore : IActivityStore
{
    public const int MaximumPageSize = 100;
    private const long MaximumDatabaseBytes = 32 * 1024 * 1024;
    private const int MaximumDatabasePages = 8192;
    private readonly string filePath;

    public LocalActivityStore(string? filePath = null)
    {
        this.filePath = Path.GetFullPath(filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrameForge",
            "activity.db"));
    }

    public async Task RecordAsync(ActivityEvent activityEvent, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync((connection, transaction) =>
        {
            Validate(activityEvent);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO activity_events (event_id, operation_id, event_kind, occurred_at_utc)
                VALUES ($event, $operation, $kind, $occurred);
                """;
            command.Parameters.AddWithValue("$event", Guid.NewGuid().ToString("N"));
            command.Parameters.AddWithValue("$operation", activityEvent.OperationId.ToString("N"));
            command.Parameters.AddWithValue("$kind", (int)activityEvent.Kind);
            command.Parameters.AddWithValue("$occurred",
                activityEvent.OccurredAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);
    }

    public Task<ActivityPage> LoadPageAsync(
        ActivityFilter filter,
        int pageIndex,
        int pageSize,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync((connection, transaction) =>
        {
            if (!Enum.IsDefined(filter))
            {
                throw new InvalidDataException("Le filtre d’activité est invalide.");
            }

            if (pageIndex < 0 || pageSize is < 1 or > MaximumPageSize)
            {
                throw new InvalidDataException("La pagination d’activité est invalide.");
            }

            var totalCount = Count(connection, transaction, filter);
            var totalEventCount = filter == ActivityFilter.All
                ? totalCount
                : Count(connection, transaction, ActivityFilter.All);
            var pageCount = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            var boundedPageIndex = Math.Min(pageIndex, pageCount - 1);
            var items = ReadPage(connection, transaction, filter, boundedPageIndex, pageSize);
            return new ActivityPage(items, totalCount, boundedPageIndex, pageSize, totalEventCount);
        }, cancellationToken);

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await ExecuteAsync((connection, transaction) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM activity_events;";
            command.ExecuteNonQuery();
            return true;
        }, cancellationToken);
    }

    private Task<T> ExecuteAsync<T>(
        Func<SqliteConnection, SqliteTransaction, T> operation,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                PrepareDestination();
                using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = filePath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false,
                    DefaultTimeout = 2
                }.ToString());
                connection.Open();
                using (var limitCommand = connection.CreateCommand())
                {
                    limitCommand.CommandText = $"PRAGMA max_page_count = {MaximumDatabasePages};";
                    limitCommand.ExecuteScalar();
                }

                using var transaction = connection.BeginTransaction();
                using (var schema = connection.CreateCommand())
                {
                    schema.Transaction = transaction;
                    schema.CommandText = """
                        CREATE TABLE IF NOT EXISTS activity_events (
                            event_id TEXT PRIMARY KEY,
                            operation_id TEXT NOT NULL,
                            event_kind INTEGER NOT NULL CHECK (event_kind BETWEEN 0 AND 3),
                            occurred_at_utc TEXT NOT NULL
                        );
                        """;
                    schema.ExecuteNonQuery();
                }

                var result = operation(connection, transaction);
                cancellationToken.ThrowIfCancellationRequested();
                transaction.Commit();
                return result;
            }
            catch (Exception exception) when (exception is SqliteException or InvalidDataException
                or IOException or UnauthorizedAccessException or ArgumentException
                or FormatException or InvalidOperationException or OverflowException)
            {
                throw new ActivityStoreException("Le journal d’activité local est indisponible.", exception);
            }
        }, cancellationToken);
    }

    private void PrepareDestination()
    {
        var directoryPath = Path.GetDirectoryName(filePath)
            ?? throw new InvalidDataException("La destination du journal est invalide.");
        EnsureDirectoryPathIsSafe(directoryPath);
        foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
        {
            var file = new FileInfo(filePath + suffix);
            if (file.LinkTarget is not null
                || (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                throw new InvalidDataException("Le journal et ses fichiers SQLite ne peuvent pas être des liens symboliques.");
            }
        }

        var database = new FileInfo(filePath);
        if (database.Exists && database.Length > MaximumDatabaseBytes)
        {
            throw new InvalidDataException("Le journal dépasse sa taille maximale.");
        }
    }

    private static void EnsureDirectoryPathIsSafe(string directoryPath)
    {
        var fullPath = Path.GetFullPath(directoryPath);
        var root = Path.GetPathRoot(fullPath)
            ?? throw new InvalidDataException("La destination du journal est invalide.");
        var current = root;
        foreach (var segment in fullPath[root.Length..]
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            var directory = new DirectoryInfo(current);
            if (directory.LinkTarget is not null
                || (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                throw new InvalidDataException("Le dossier du journal ne peut pas contenir de liens symboliques.");
            }

            if (!directory.Exists)
            {
                directory.Create();
                directory.Refresh();
                if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException("Le dossier du journal n’est pas sûr.");
                }
            }
        }
    }

    private static void Validate(ActivityEvent activityEvent)
    {
        if (activityEvent.OperationId == Guid.Empty || !Enum.IsDefined(activityEvent.Kind))
        {
            throw new InvalidDataException("L’événement d’activité est invalide.");
        }
    }

    private static int Count(
        SqliteConnection connection,
        SqliteTransaction transaction,
        ActivityFilter filter)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = filter == ActivityFilter.All
            ? "SELECT COUNT(*) FROM activity_events;"
            : "SELECT COUNT(*) FROM activity_events WHERE event_kind = $kind;";
        if (filter != ActivityFilter.All)
        {
            command.Parameters.AddWithValue("$kind", FilterKind(filter));
        }

        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static IReadOnlyList<ActivityEvent> ReadPage(
        SqliteConnection connection,
        SqliteTransaction transaction,
        ActivityFilter filter,
        int pageIndex,
        int pageSize)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = filter == ActivityFilter.All
            ? """
              SELECT operation_id, event_kind, occurred_at_utc
              FROM activity_events ORDER BY rowid DESC LIMIT $limit OFFSET $offset;
              """
            : """
              SELECT operation_id, event_kind, occurred_at_utc
              FROM activity_events WHERE event_kind = $kind
              ORDER BY rowid DESC LIMIT $limit OFFSET $offset;
              """;
        if (filter != ActivityFilter.All)
        {
            command.Parameters.AddWithValue("$kind", FilterKind(filter));
        }

        command.Parameters.AddWithValue("$limit", pageSize);
        command.Parameters.AddWithValue("$offset", checked(pageIndex * pageSize));
        using var reader = command.ExecuteReader();
        var items = new List<ActivityEvent>(pageSize);
        while (reader.Read())
        {
            var activityEvent = new ActivityEvent(
                Guid.ParseExact(reader.GetString(0), "N"),
                (ActivityEventKind)reader.GetInt32(1),
                DateTimeOffset.ParseExact(reader.GetString(2), "O", CultureInfo.InvariantCulture));
            Validate(activityEvent);
            items.Add(activityEvent);
        }

        return items.AsReadOnly();
    }

    private static int FilterKind(ActivityFilter filter) => filter switch
    {
        ActivityFilter.Started => (int)ActivityEventKind.Started,
        ActivityFilter.Completed => (int)ActivityEventKind.Completed,
        ActivityFilter.Failed => (int)ActivityEventKind.Failed,
        ActivityFilter.Cancelled => (int)ActivityEventKind.Cancelled,
        _ => throw new InvalidDataException("Le filtre d’activité est invalide.")
    };
}
