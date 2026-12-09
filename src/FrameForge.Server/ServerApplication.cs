using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FrameForge.Core;
using FrameForge.Server.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server;

public static class ServerApplication
{
    private const string TrustedProxiesConfigurationKey = "FrameForge:TrustedProxies";

    public static WebApplication Create(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var trustedProxies = ReadTrustedProxies(builder.Configuration[TrustedProxiesConfigurationKey]);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxRequestBodySize = 64 * 1024;
            options.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
        });
        builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.Converters.Add(
                new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        });
        builder.Services.AddOpenApi("v1", options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "FrameForge Server API";
                document.Info.Version = "1.0.0";
                document.Info.Description = "API locale de lecture du catalogue FrameForge. Le serveur n’exécute aucune recette.";
                return Task.CompletedTask;
            });
        });
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var trustedProxy in trustedProxies)
            {
                options.KnownProxies.Add(trustedProxy);
            }

            options.ForwardedHeaders = trustedProxies.Length == 0
                ? ForwardedHeaders.None
                : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = null;
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("api", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress ?? IPAddress.None,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });

        var storage = new ServerStorageOptions(
            builder.Configuration[ServerStorageOptions.DataDirectoryConfigurationKey],
            builder.Environment.ContentRootPath);
        builder.Services.AddSingleton(storage);
        builder.Services.AddDbContextFactory<ServerDbContext>(options => options.UseSqlite(storage.ConnectionString));
        builder.Services.AddSingleton<ServerCatalogStore>();
        builder.Services.AddHostedService<ServerDatabaseInitializer>();

        var app = builder.Build();
        app.UseExceptionHandler(errorApp => errorApp.Run(context =>
            Results.Problem(
                title: "Lecture du stockage impossible",
                detail: "Le serveur ne peut pas lire les données locales. Vérifiez l'état du stockage.",
                statusCode: StatusCodes.Status500InternalServerError).ExecuteAsync(context)));
        app.UseForwardedHeaders();
        app.Use(async (context, next) =>
        {
            if (ServerTransportPolicy.RequiresHttps(context.Connection.RemoteIpAddress)
                && !context.Request.IsHttps)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "HTTPS requis",
                    Detail = "Les connexions non locales doivent utiliser HTTPS."
                });
                return;
            }

            await next();
        });
        app.UseRateLimiter();

        var api = app.MapGroup("/api/v1").RequireRateLimiting("api");
        api.MapGet("/health", () => TypedResults.Ok(new ServerHealthResponse("ok")))
            .WithSummary("Vérifier l’état du serveur");
        api.MapGet("/catalog", async (ServerCatalogStore catalog, CancellationToken cancellationToken) =>
            TypedResults.Ok(await catalog.ReadFrameworksAsync(cancellationToken)))
            .WithSummary("Lire le catalogue local");
        api.MapGet("/frameworks/{id}", async (string id, ServerCatalogStore catalog, CancellationToken cancellationToken) =>
        {
            var framework = await catalog.FindFrameworkAsync(id, cancellationToken);
            return framework is null
                ? Results.Problem(
                    title: "Framework introuvable",
                    detail: "Aucune fiche ne correspond à cet identifiant.",
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(framework);
        }).WithSummary("Lire une fiche framework")
            .Produces<FrameworkDefinition>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/recipes", async (ServerCatalogStore catalog, CancellationToken cancellationToken) =>
            TypedResults.Ok(await catalog.ReadRecipesAsync(cancellationToken)))
            .WithSummary("Lire les recettes déclaratives locales");
        api.MapGet("/recipes/{id}", async (string id, ServerCatalogStore catalog, CancellationToken cancellationToken) =>
        {
            var recipe = await catalog.FindRecipeAsync(id, cancellationToken);
            return recipe is null
                ? Results.Problem(
                    title: "Recette introuvable",
                    detail: "Aucune recette ne correspond à cet identifiant.",
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(recipe);
        }).WithSummary("Lire une recette déclarative")
            .Produces<RecipeDefinition>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        app.MapOpenApi("/openapi/{documentName}.json")
            .RequireRateLimiting("api");

        return app;
    }

    public sealed record ServerHealthResponse(string Status);

    private static IPAddress[] ReadTrustedProxies(string? configuredProxies)
    {
        if (string.IsNullOrWhiteSpace(configuredProxies))
        {
            return [];
        }

        var proxies = new List<IPAddress>();
        foreach (var value in configuredProxies.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!IPAddress.TryParse(value, out var address))
            {
                throw new InvalidOperationException(
                    $"L'adresse de proxy de confiance « {value} » configurée dans {TrustedProxiesConfigurationKey} est invalide.");
            }

            if (!proxies.Contains(address))
            {
                proxies.Add(address);
            }
        }

        return proxies.ToArray();
    }
}
