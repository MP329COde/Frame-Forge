using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Server.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FrameForge.Server;

internal static class SharedDocumentEndpoints
{
    public static void MapSharedDocuments(this RouteGroupBuilder api)
    {
        var documents = api.MapGroup("").AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (DocumentRequestException exception)
            {
                CloseOversizedConnection(context.HttpContext, exception.StatusCode);
                return Results.Problem(statusCode: exception.StatusCode, title: exception.Message);
            }
            catch (JsonException)
            {
                return Results.Problem(statusCode: 400, title: "Document JSON invalide ou hors limites.");
            }
            catch (BadHttpRequestException exception)
            {
                CloseOversizedConnection(context.HttpContext, exception.StatusCode);
                return Results.Problem(statusCode: exception.StatusCode, title: "Corps de requête invalide ou trop volumineux.");
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Problem(statusCode: 412, title: "La révision a changé.");
            }
            catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
            {
                return Results.Problem(statusCode: 409, title: "Un identifiant ou une version existe déjà.");
            }
            catch (Exception exception) when (exception is SqliteException { SqliteErrorCode: 5 or 6 }
                || exception is DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 5 or 6 } }
                || IsPostgreSqlContention(exception))
            {
                context.HttpContext.Response.Headers.RetryAfter = "1";
                return Results.Problem(statusCode: 503, title: "Stockage occupé. Réessayez.");
            }
        });

        documents.MapGet("/recipes", async (HttpContext http, ServerCatalogStore store, CancellationToken token) =>
        {
            var (offset, limit) = ReadPage(http.Request);
            return Results.Ok(await store.ReadRecipesAsync(token, offset, limit));
        }).WithMetadata(new ServerApplication.ApiScopeMetadata("read"))
            .Produces<IReadOnlyList<RecipeDefinition>>().WithSummary("Lire une page de recettes déclaratives");

        documents.MapGet("/templates", async (HttpContext http, SharedDocumentStore store, CancellationToken token) =>
        {
            var (offset, limit) = ReadPage(http.Request);
            return Results.Ok(await store.ListTemplatesAsync(offset, limit, token));
        }).WithMetadata(new ServerApplication.ApiScopeMetadata("read"))
            .Produces<IReadOnlyList<SharedTemplateDefinition>>().WithSummary("Lire une page de modèles partagés");

        foreach (var kind in new[] { "recipes", "templates" })
        {
            var collection = kind;
            documents.MapGet($"/{collection}/{{id}}", async (
                string id, HttpContext http, SharedDocumentStore store, CancellationToken token) =>
            {
                EnsureQueryNames(http.Request);
                var normalizedId = NormalizeReadId(id);
                var item = await store.FindAsync(collection, normalizedId, null, token);
                if (item is null)
                {
                    return Results.Problem(statusCode: 404,
                        title: collection == "recipes" ? "Recette introuvable" : "Modèle introuvable");
                }

                http.Response.Headers.ETag = ETag(item.Revision);
                return Results.Ok(SharedDocumentStore.ParseJson(item.Json));
            }).WithMetadata(new ServerApplication.ApiScopeMetadata("read"))
                .Produces(200, collection == "recipes" ? typeof(RecipeDefinition) : typeof(SharedTemplateDefinition))
                .ProducesProblem(404).WithSummary("Lire le document courant et son ETag");

            documents.MapGet($"/{collection}/{{id}}/versions", async (
                string id, HttpContext http, SharedDocumentStore store, CancellationToken token) =>
            {
                var (offset, limit) = ReadPage(http.Request);
                return Results.Ok(await store.VersionsAsync(collection, NormalizeReadId(id), offset, limit, token));
            }).WithMetadata(new ServerApplication.ApiScopeMetadata("read"))
                .Produces<IReadOnlyList<DocumentVersion>>().WithSummary("Lire les versions immuables");

            documents.MapGet($"/{collection}/{{id}}/versions/{{version}}", async (
                string id, string version, HttpContext http, SharedDocumentStore store, CancellationToken token) =>
            {
                EnsureQueryNames(http.Request);
                if (!SharedDocumentContracts.IsVersion(version))
                {
                    throw new DocumentRequestException(400, "Version invalide.");
                }

                var item = await store.FindAsync(collection, NormalizeReadId(id), version, token);
                if (item is null)
                {
                    return Results.Problem(statusCode: 404, title: "Version introuvable.");
                }

                http.Response.Headers.ETag = ETag(item.Revision);
                return Results.Ok(SharedDocumentStore.ParseJson(item.Json));
            }).WithMetadata(new ServerApplication.ApiScopeMetadata("read"))
                .Produces(200, collection == "recipes" ? typeof(RecipeDefinition) : typeof(SharedTemplateDefinition))
                .ProducesProblem(404).WithSummary("Lire une version immuable, même après retrait");

            documents.MapPost($"/{collection}", (HttpContext http, SharedDocumentStore store, CancellationToken token) =>
                MutateAsync(collection, null, http, store, create: true, delete: false, token))
                .WithMetadata(new ServerApplication.ApiScopeMetadata("write"))
                .Accepts(collection == "recipes" ? typeof(RecipeDefinition) : typeof(SharedTemplateDefinition), "application/json")
                .Produces(201, collection == "recipes" ? typeof(RecipeDefinition) : typeof(SharedTemplateDefinition))
                .ProducesProblem(409).WithSummary("Publier explicitement un nouvel identifiant");

            documents.MapPut($"/{collection}/{{id}}", (string id, HttpContext http, SharedDocumentStore store, CancellationToken token) =>
                MutateAsync(collection, id, http, store, create: false, delete: false, token))
                .WithMetadata(new ServerApplication.ApiScopeMetadata("write"))
                .Accepts(collection == "recipes" ? typeof(RecipeDefinition) : typeof(SharedTemplateDefinition), "application/json")
                .Produces(200, collection == "recipes" ? typeof(RecipeDefinition) : typeof(SharedTemplateDefinition))
                .ProducesProblem(412).ProducesProblem(428)
                .WithSummary("Publier une nouvelle version avec If-Match obligatoire");

            documents.MapDelete($"/{collection}/{{id}}", (string id, HttpContext http, SharedDocumentStore store, CancellationToken token) =>
                MutateAsync(collection, id, http, store, create: false, delete: true, token))
                .WithMetadata(new ServerApplication.ApiScopeMetadata("write"))
                .Produces(204).ProducesProblem(412).ProducesProblem(428)
                .WithSummary("Retirer explicitement le document courant avec If-Match");
        }

        documents.MapGet("/sync", async (HttpContext http, SharedDocumentStore store, CancellationToken token) =>
        {
            EnsureQueryNames(http.Request, "after", "until", "limit");
            var after = ReadNumber(http.Request, "after", 0);
            var until = http.Request.Query.ContainsKey("until") ? ReadNumber(http.Request, "until", 0) : (long?)null;
            var limit = ReadNumber(http.Request, "limit", 20);
            if (limit is < 1 or > SharedDocumentContracts.MaximumPageSize)
            {
                throw new DocumentRequestException(400, "La limite doit être comprise entre 1 et 100.");
            }

            return Results.Ok(await store.SynchronizeAsync(after, until, (int)limit, token));
        }).WithMetadata(new ServerApplication.ApiScopeMetadata("read"))
            .Produces<SynchronizationPage>().ProducesProblem(400)
            .WithSummary("Synchroniser recettes et modèles par séquence, avec tombstones");
    }

    private static async Task<IResult> MutateAsync(
        string kind, string? id, HttpContext http, SharedDocumentStore store,
        bool create, bool delete, CancellationToken token)
    {
        EnsureQueryNames(http.Request);
        long? expected = null;
        if (!create)
        {
            if (!SharedDocumentContracts.IsId(id))
            {
                throw new DocumentRequestException(400, "Identifiant canonique requis.");
            }

            var match = http.Request.Headers.IfMatch;
            if (match.Count == 0)
            {
                throw new DocumentRequestException(428, "If-Match est obligatoire.");
            }

            var value = match.ToString();
            if (match.Count != 1 || value.Length < 3 || value[0] != '"' || value[^1] != '"'
                || !long.TryParse(value.AsSpan(1, value.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
                || revision < 1 || value != ETag(revision))
            {
                throw new DocumentRequestException(400, "If-Match doit contenir un unique ETag fort numérique.");
            }

            expected = revision;
        }
        else if (http.Request.Headers.ContainsKey("If-Match") || http.Request.Headers.ContainsKey("If-None-Match"))
        {
            throw new DocumentRequestException(400, "POST refuse les préconditions : l’identifiant doit être nouveau.");
        }

        ValidatedDocument? document = null;
        if (delete)
        {
            var probe = new byte[1];
            if (await http.Request.Body.ReadAsync(probe, token) != 0)
            {
                throw new DocumentRequestException(400, "DELETE ne prend pas de corps.");
            }
        }
        else
        {
            if (!MediaTypeHeaderValue.TryParse(http.Request.ContentType, out var contentType)
                || !string.Equals(contentType.MediaType, "application/json", StringComparison.OrdinalIgnoreCase)
                || contentType.Parameters.Any(parameter => !string.Equals(parameter.Name, "charset", StringComparison.OrdinalIgnoreCase))
                || (contentType.CharSet is { } charset && !charset.Trim('"').Equals("utf-8", StringComparison.OrdinalIgnoreCase))
                || http.Request.Headers.ContainsKey("Content-Encoding"))
            {
                throw new DocumentRequestException(415, "Utilisez application/json en UTF-8, sans compression.");
            }

            if (http.Request.ContentLength > SharedDocumentContracts.MaximumBodyBytes)
            {
                throw new DocumentRequestException(413, "Le corps dépasse 65 536 octets.");
            }

            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int count;
            while ((count = await http.Request.Body.ReadAsync(chunk, token)) > 0)
            {
                if (buffer.Length + count > SharedDocumentContracts.MaximumBodyBytes)
                {
                    throw new DocumentRequestException(413, "Le corps dépasse 65 536 octets.");
                }

                buffer.Write(chunk, 0, count);
            }

            document = SharedDocumentContracts.Parse(kind, buffer.ToArray());
            if (!create && id != document.Id)
            {
                throw new DocumentRequestException(400, "L’identifiant du corps doit correspondre à la route.");
            }

            id = document.Id;
        }

        var resultRevision = await store.MutateAsync(kind, id!, document, expected, create, token);
        http.Response.Headers.ETag = ETag(resultRevision);
        if (delete)
        {
            return Results.NoContent();
        }

        return create
            ? Results.Created($"/api/v1/{kind}/{id}", SharedDocumentStore.ParseJson(document!.Json))
            : Results.Ok(SharedDocumentStore.ParseJson(document!.Json));
    }

    private static string NormalizeReadId(string id)
    {
        if (id.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-'))
        {
            throw new DocumentRequestException(400, "Identifiant invalide.");
        }

        var normalized = id.ToLowerInvariant();
        return SharedDocumentContracts.IsId(normalized)
            ? normalized : throw new DocumentRequestException(400, "Identifiant invalide.");
    }

    private static (int Offset, int Limit) ReadPage(HttpRequest request)
    {
        EnsureQueryNames(request, "offset", "limit");
        var offset = ReadNumber(request, "offset", 0);
        var limit = ReadNumber(request, "limit", 20);
        if (offset is < 0 or > 100_000 || limit is < 1 or > SharedDocumentContracts.MaximumPageSize)
        {
            throw new DocumentRequestException(400, "Pagination invalide (offset 0–100 000, limit 1–100).");
        }

        return ((int)offset, (int)limit);
    }

    private static void EnsureQueryNames(HttpRequest request, params string[] allowed)
    {
        if (request.Query.Keys.Any(key => !allowed.Contains(key, StringComparer.Ordinal)))
        {
            throw new DocumentRequestException(400, "Paramètre de requête inconnu.");
        }
    }

    private static long ReadNumber(HttpRequest request, string name, long defaultValue)
    {
        if (!request.Query.TryGetValue(name, out var values))
        {
            return defaultValue;
        }

        if (values.Count != 1 || !long.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            throw new DocumentRequestException(400, "Paramètre numérique invalide.");
        }

        return value;
    }

    private static string ETag(long revision) => $"\"{revision.ToString(CultureInfo.InvariantCulture)}\"";

    private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is SqliteException { SqliteErrorCode: 19 }
        or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private static bool IsPostgreSqlContention(Exception exception)
    {
        var postgresException = exception as PostgresException
            ?? (exception as DbUpdateException)?.InnerException as PostgresException;
        return postgresException?.SqlState is PostgresErrorCodes.DeadlockDetected
            or PostgresErrorCodes.SerializationFailure
            or PostgresErrorCodes.LockNotAvailable;
    }

    private static void CloseOversizedConnection(HttpContext http, int statusCode)
    {
        // Do not advertise keep-alive before Kestrel rejects an unread oversized body while draining it.
        if ((statusCode == 413 || http.Request.ContentLength > SharedDocumentContracts.MaximumBodyBytes)
            && http.Request.Protocol.StartsWith("HTTP/1.", StringComparison.Ordinal))
        {
            http.Response.Headers.Connection = "close";
        }
    }
}
