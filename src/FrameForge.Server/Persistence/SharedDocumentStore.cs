using System.Text.Json;
using FrameForge.Core;
using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server.Persistence;

public sealed class SharedDocumentStore(IDbContextFactory<ServerDbContext> contextFactory)
{
    internal static async Task SeedAsync(ServerDbContext context, CancellationToken cancellationToken)
    {
        if (await context.CatalogImports.AnyAsync(import => import.Source == "shared-documents-v1", cancellationToken))
        {
            return;
        }

        foreach (var recipe in await context.Recipes.OrderBy(recipe => recipe.Position).ToListAsync(cancellationToken))
        {
            var head = new SharedDocumentHead { Kind = "recipes", Id = recipe.Id, Version = recipe.Version, Revision = 1 };
            context.DocumentHeads.Add(head);
            AddVersion(context, head, recipe.Json);
        }

        context.CatalogImports.Add(new CatalogImport { Source = "shared-documents-v1", ImportedAtUtc = DateTime.UtcNow });
        await context.SaveChangesAsync(cancellationToken);
    }

    internal async Task<SharedDocumentVersion?> FindAsync(
        string kind, string id, string? version, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var query = context.DocumentVersions.AsNoTracking().Where(item => item.Kind == kind && item.Id == id);
        if (version is not null)
        {
            return await query.SingleOrDefaultAsync(item => item.Version == version, cancellationToken);
        }

        if (kind == "recipes")
        {
            return await (from recipe in context.Recipes.AsNoTracking()
                          join head in context.DocumentHeads on recipe.Id equals head.Id
                          where head.Kind == kind && head.Id == id && !head.Deleted
                          select new SharedDocumentVersion
                          {
                              Kind = kind,
                              Id = head.Id,
                              Version = head.Version,
                              Revision = head.Revision,
                              Json = recipe.Json
                          }).SingleOrDefaultAsync(cancellationToken);
        }

        return await (from item in query
                      join head in context.DocumentHeads on new { item.Kind, item.Id, item.Version }
                          equals new { head.Kind, head.Id, head.Version }
                      where !head.Deleted
                      select item).SingleOrDefaultAsync(cancellationToken);
    }

    internal async Task<IReadOnlyList<JsonElement>> ListTemplatesAsync(
        int offset, int limit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var json = await (from head in context.DocumentHeads.AsNoTracking()
                          join item in context.DocumentVersions on new { head.Kind, head.Id, head.Version }
                              equals new { item.Kind, item.Id, item.Version }
                          where head.Kind == "templates" && !head.Deleted
                          orderby head.Id
                          select item.Json).Skip(offset).Take(limit).ToListAsync(cancellationToken);
        return json.Select(ParseJson).ToArray();
    }

    internal async Task<IReadOnlyList<DocumentVersion>> VersionsAsync(
        string kind, string id, int offset, int limit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.DocumentVersions.AsNoTracking()
            .Where(item => item.Kind == kind && item.Id == id).OrderBy(item => item.Revision)
            .Skip(offset).Take(limit).Select(item => new DocumentVersion(item.Version, item.Revision))
            .ToListAsync(cancellationToken);
    }

    internal async Task<long> MutateAsync(
        string kind, string id, ValidatedDocument? document, long? expectedRevision, bool create,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // SQLite begins an IMMEDIATE transaction: validation and all writes share the writer lock.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var head = await context.DocumentHeads.SingleOrDefaultAsync(
            item => item.Kind == kind && item.Id == id, cancellationToken);
        if (create)
        {
            if (head is not null)
            {
                throw new DocumentRequestException(409, "Cet identifiant est déjà réservé, même après suppression.");
            }

            head = new SharedDocumentHead { Kind = kind, Id = id, Version = document!.Version, Revision = 0 };
            context.DocumentHeads.Add(head);
        }
        else
        {
            if (head is null || head.Deleted)
            {
                throw new DocumentRequestException(404, "Document introuvable.");
            }

            if (head.Revision != expectedRevision)
            {
                throw new DocumentRequestException(412, "La révision a changé. Relisez le document.");
            }
        }

        if (document is not null)
        {
            if (await context.DocumentVersions.AnyAsync(
                item => item.Kind == kind && item.Id == id && item.Version == document.Version, cancellationToken))
            {
                throw new DocumentRequestException(409, "Cette version est immuable et existe déjà.");
            }

            await ValidateReferencesAsync(context, document, cancellationToken);
            head.Version = document.Version;
        }

        head.Revision++;
        head.Deleted = document is null;
        if (document is null)
        {
            context.DocumentChanges.Add(new SharedDocumentChange
            {
                Kind = kind,
                Id = id,
                Version = head.Version,
                Revision = head.Revision,
                Deleted = true
            });
        }
        else
        {
            AddVersion(context, head, document.Json);
        }

        if (kind == "recipes")
        {
            var stored = await context.Recipes.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
            if (document is null)
            {
                if (stored is not null)
                {
                    context.Recipes.Remove(stored);
                }
            }
            else if (stored is null)
            {
                context.Recipes.Add(new StoredRecipe
                {
                    Id = id,
                    FrameworkId = document.Recipe!.FrameworkId,
                    Version = document.Version,
                    Json = document.Json,
                    Position = int.MaxValue
                });
            }
            else
            {
                stored.FrameworkId = document.Recipe!.FrameworkId;
                stored.Version = document.Version;
                stored.Json = document.Json;
            }
        }

        context.AuditEntries.Add(new ServerAuditEntry
        {
            Action = document is null ? "document.deleted" : create ? "document.published" : "document.updated",
            Scope = "write",
            OccurredAtUtc = DateTime.UtcNow,
            Succeeded = true
        });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return head.Revision;
    }

    internal async Task<SynchronizationPage> SynchronizeAsync(
        long after, long? until, int limit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var maximum = await context.DocumentChanges.Select(change => (long?)change.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        var upperBound = until ?? maximum;
        if (after < 0 || upperBound < after || upperBound > maximum)
        {
            throw new DocumentRequestException(400, "Curseur ou borne de synchronisation invalide.");
        }

        var records = await context.DocumentChanges.AsNoTracking()
            .Where(change => change.Sequence > after && change.Sequence <= upperBound)
            .OrderBy(change => change.Sequence).Take(limit).ToListAsync(cancellationToken);
        var changes = new List<DocumentChange>();
        var cursor = after;
        foreach (var record in records)
        {
            changes.Add(new DocumentChange(record.Sequence, record.Kind, record.Id, record.Version,
                record.Revision, record.Deleted, record.Json is null ? null : ParseJson(record.Json)));
            var candidate = new SynchronizationPage(upperBound, upperBound, false, changes);
            if (JsonSerializer.SerializeToUtf8Bytes(candidate, SharedDocumentContracts.JsonOptions).Length
                > SharedDocumentContracts.MaximumSyncBytes)
            {
                changes.RemoveAt(changes.Count - 1);
                break;
            }

            cursor = record.Sequence;
        }

        var more = await context.DocumentChanges.AnyAsync(
            change => change.Sequence > cursor && change.Sequence <= upperBound, cancellationToken);
        return new SynchronizationPage(more ? cursor : upperBound, upperBound, more, changes);
    }

    private static async Task ValidateReferencesAsync(
        ServerDbContext context, ValidatedDocument document, CancellationToken cancellationToken)
    {
        RecipeDefinition recipe;
        IReadOnlyList<string> requestedModules;
        if (document.Recipe is { } definition)
        {
            recipe = definition;
            if (!await context.Frameworks.AnyAsync(item => item.Id == recipe.FrameworkId, cancellationToken))
            {
                throw new DocumentRequestException(400, "Le framework référencé est absent du catalogue.");
            }

            requestedModules = recipe.Modules;
        }
        else
        {
            var template = document.Template!;
            var referenced = await context.DocumentVersions.AsNoTracking().SingleOrDefaultAsync(
                item => item.Kind == "recipes" && item.Id == template.RecipeId
                    && item.Version == template.RecipeVersion, cancellationToken);
            if (referenced is null)
            {
                throw new DocumentRequestException(400, "La version de recette référencée est introuvable.");
            }

            recipe = JsonSerializer.Deserialize<RecipeDefinition>(referenced.Json, ServerCatalogStore.SerializerOptions)!;
            requestedModules = recipe.Modules.Concat(template.ModuleIds).Distinct(StringComparer.Ordinal).ToArray();
        }

        if (!ModuleDependencyResolver.Resolve(ModuleCatalog.LoadEmbedded().Modules, recipe.FrameworkId, requestedModules).Succeeded)
        {
            throw new DocumentRequestException(400, "Les modules sont inconnus, incompatibles ou en conflit.");
        }
    }

    private static void AddVersion(ServerDbContext context, SharedDocumentHead head, string json)
    {
        context.DocumentVersions.Add(new SharedDocumentVersion
        {
            Kind = head.Kind,
            Id = head.Id,
            Version = head.Version,
            Revision = head.Revision,
            Json = json
        });
        context.DocumentChanges.Add(new SharedDocumentChange
        {
            Kind = head.Kind,
            Id = head.Id,
            Version = head.Version,
            Revision = head.Revision,
            Json = json
        });
    }

    internal static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

internal sealed class DocumentRequestException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
