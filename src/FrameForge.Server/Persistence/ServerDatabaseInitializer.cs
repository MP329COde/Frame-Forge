using System.Diagnostics;
using System.Text.Json;
using FrameForge.Core;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server.Persistence;

internal sealed class ServerDatabaseInitializer(
    ServerStorageOptions storage,
    IDbContextFactory<ServerDbContext> contextFactory) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            storage.PrepareDirectory();
            await using var initializationLock = await AcquireLockAsync(cancellationToken);
            storage.ValidatePaths();

            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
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

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or SqliteException or DbUpdateException or InvalidOperationException or JsonException)
        {
            throw new InvalidOperationException(
                "Impossible d'initialiser le stockage SQLite du serveur. Vérifiez le répertoire de données, ses droits d'accès et l'état de la base.",
                exception);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task<FileStream> AcquireLockAsync(CancellationToken cancellationToken)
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
}
