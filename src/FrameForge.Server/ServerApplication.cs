using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FrameForge.Core;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;

namespace FrameForge.Server;

public static class ServerApplication
{
    private const string TrustedProxiesConfigurationKey = "FrameForge:TrustedProxies";

    private const string OpenApiDocument = """
        {
          "openapi": "3.1.0",
          "info": {
            "title": "FrameForge Server API",
            "version": "1.0.0",
            "description": "API locale de lecture du catalogue FrameForge. Le serveur n'exécute aucune recette."
          },
          "paths": {
            "/api/v1/health": {
              "get": {
                "summary": "Vérifier l'état du serveur",
                "responses": { "200": { "description": "Serveur disponible" } }
              }
            },
            "/api/v1/catalog": {
              "get": {
                "summary": "Lire le catalogue local",
                "responses": { "200": { "description": "Liste des frameworks" } }
              }
            },
            "/api/v1/frameworks/{id}": {
              "get": {
                "summary": "Lire une fiche framework",
                "parameters": [
                  {
                    "name": "id",
                    "in": "path",
                    "required": true,
                    "schema": { "type": "string" }
                  }
                ],
                "responses": {
                  "200": { "description": "Fiche trouvée" },
                  "404": { "description": "Fiche inconnue" }
                }
              }
            }
          }
        }
        """;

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
                new JsonStringEnumConverter<FrameworkSupportLevel>(JsonNamingPolicy.CamelCase));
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

        var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json");
        using (var stream = File.OpenRead(catalogPath))
        {
            builder.Services.AddSingleton(FrameworkCatalog.Load(stream));
        }

        var app = builder.Build();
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
        api.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        api.MapGet("/catalog", (FrameworkCatalog catalog) => Results.Ok(catalog.Frameworks));
        api.MapGet("/frameworks/{id}", (string id, FrameworkCatalog catalog) =>
        {
            var framework = catalog.FindById(id);
            return framework is null
                ? Results.Problem(
                    title: "Framework introuvable",
                    detail: "Aucune fiche ne correspond à cet identifiant.",
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(framework);
        });
        app.MapGet("/openapi/v1.json", () =>
                Results.Content(OpenApiDocument, "application/vnd.oai.openapi+json"))
            .RequireRateLimiting("api");

        return app;
    }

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
