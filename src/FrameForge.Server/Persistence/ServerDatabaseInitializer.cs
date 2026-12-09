using System.Diagnostics;
using System.Text.Json;
using FrameForge.Core;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace FrameForge.Server.Persistence;

internal sealed class ServerDatabaseInitializer(
    ServerDatabaseOptions database,
    IDbContextFactory<ServerDbContext> contextFactory) : IHostedService
{
    private const long PostgreSqlInitializationLock = 41556822139003;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            database.SqliteStorage?.PrepareDirectory();
            await using var initializationLock = database.SqliteStorage is { } storage
                ? await AcquireLockAsync(storage, cancellationToken)
                : null;
            database.SqliteStorage?.ValidatePaths();

            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            if (database.Provider == ServerDatabaseProvider.PostgreSql)
            {
                await AcquirePostgreSqlInitializationLockAsync(context, cancellationToken);
            }

            if (!await context.CatalogImports.AnyAsync(import => import.Source == "bundled-catalog", cancellationToken))
            {
                var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json");
                using var stream = File.OpenRead(catalogPath);
                var frameworks = FrameworkCatalog.Load(stream).Frameworks;
                var recipes = RecipeCatalog.LoadEmbedded().Recipes;
                for (var position = 0; position < frameworks.Count; position++)
                {
                    var framework = frameworks[position];
                    context.Frameworks.Add(new StoredFramework
                    {
                        Id = framework.Id,
                        Position = position,
                        Json = JsonSerializer.Serialize(framework, ServerCatalogStore.SerializerOptions)
                    });
                }

                for (var position = 0; position < recipes.Count; position++)
                {
                    var recipe = recipes[position];
                    if (!frameworks.Any(framework => framework.Id == recipe.FrameworkId))
                    {
                        throw new InvalidDataException("Une recette intégrée référence un framework absent du catalogue.");
                    }

                    context.Recipes.Add(new StoredRecipe
                    {
                        Id = recipe.Id,
                        FrameworkId = recipe.FrameworkId,
                        Version = recipe.Version,
                        Position = position,
                        Json = JsonSerializer.Serialize(recipe, ServerCatalogStore.SerializerOptions)
                    });
                }

                context.CatalogImports.Add(new CatalogImport
                {
                    Source = "bundled-catalog",
                    ImportedAtUtc = DateTime.UtcNow
                });
                await context.SaveChangesAsync(cancellationToken);
            }

            await SharedDocumentStore.SeedAsync(context, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or SqliteException or NpgsqlException or DbUpdateException or InvalidOperationException or JsonException)
        {
            if (database.Provider == ServerDatabaseProvider.PostgreSql)
            {
                throw new InvalidOperationException(
                    "Impossible d'initialiser le stockage PostgreSQL du serveur. Vérifiez la configuration de connexion et l'état de la base.");
            }

            throw new InvalidOperationException(
                "Impossible d'initialiser le stockage SQLite du serveur. Vérifiez le répertoire de données, ses droits d'accès et l'état de la base.",
                exception);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static async Task<FileStream> AcquireLockAsync(
        ServerStorageOptions storage, CancellationToken cancellationToken)
    {
        var timeout = Stopwatch.StartNew();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(storage.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (timeout.Elapsed < TimeSpan.FromSeconds(30))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            }
        }
    }

    private static async Task AcquirePostgreSqlInitializationLockAsync(
        ServerDbContext context, CancellationToken cancellationToken)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = $"SELECT pg_advisory_xact_lock({PostgreSqlInitializationLock});";
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
