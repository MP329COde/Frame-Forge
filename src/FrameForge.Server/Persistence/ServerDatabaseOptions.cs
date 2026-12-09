using Microsoft.Extensions.Configuration;

namespace FrameForge.Server.Persistence;

public enum ServerDatabaseProvider
{
    Sqlite,
    PostgreSql
}

public sealed class ServerDatabaseOptions
{
    public const string ProviderConfigurationKey = "FrameForge:DatabaseProvider";
    public const string PostgreSqlConnectionStringConfigurationKey = "FrameForge:PostgreSqlConnectionString";

    public ServerDatabaseProvider Provider { get; }
    public ServerStorageOptions? SqliteStorage { get; }
    internal string? PostgreSqlConnectionString { get; }
    public bool SupportsSqliteBackup => Provider == ServerDatabaseProvider.Sqlite;

    private ServerDatabaseOptions(
        ServerDatabaseProvider provider,
        ServerStorageOptions? sqliteStorage,
        string? postgreSqlConnectionString)
    {
        Provider = provider;
        SqliteStorage = sqliteStorage;
        PostgreSqlConnectionString = postgreSqlConnectionString;
    }

    public static ServerDatabaseOptions Create(IConfiguration configuration, string contentRootPath)
    {
        var configuredProvider = configuration[ProviderConfigurationKey];
        if (configuredProvider is null || string.Equals(configuredProvider, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            return new ServerDatabaseOptions(
                ServerDatabaseProvider.Sqlite,
                new ServerStorageOptions(configuration[ServerStorageOptions.DataDirectoryConfigurationKey], contentRootPath),
                null);
        }

        if (!string.Equals(configuredProvider, "PostgreSql", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"{ProviderConfigurationKey} doit être Sqlite ou PostgreSql.");
        }

        var connectionString = configuration[PostgreSqlConnectionStringConfigurationKey];
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"La configuration {PostgreSqlConnectionStringConfigurationKey} est obligatoire lorsque le fournisseur PostgreSQL est sélectionné.");
        }

        return new ServerDatabaseOptions(ServerDatabaseProvider.PostgreSql, null, connectionString);
    }
}
