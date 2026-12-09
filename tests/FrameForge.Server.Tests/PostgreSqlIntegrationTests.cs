using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Server.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FrameForge.Server.Tests;

public sealed class PostgreSqlIntegrationTests
{
    private const string PortEnvironmentVariable = "FRAMEFORGE_TEST_POSTGRES_PORT";

    [Fact]
    public void DatabaseOptionsDefaultToSqliteAndRequireAnExplicitPostgreSqlConnection()
    {
        var defaults = ServerDatabaseOptions.Create(new ConfigurationBuilder().Build(), Directory.GetCurrentDirectory());
        Assert.Equal(ServerDatabaseProvider.Sqlite, defaults.Provider);
        Assert.True(defaults.SupportsSqliteBackup);

        var postgresConfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ServerDatabaseOptions.ProviderConfigurationKey] = "PostgreSql"
            })
            .Build();
        var exception = Assert.Throws<InvalidOperationException>(
            () => ServerDatabaseOptions.Create(postgresConfiguration, Directory.GetCurrentDirectory()));
        Assert.Contains(ServerDatabaseOptions.PostgreSqlConnectionStringConfigurationKey, exception.Message,
            StringComparison.Ordinal);
    }

    [PostgreSqlFact]
    public async Task PostgreSqlMigratesAndPersistsVersionedDocumentsKeysAuditAndSynchronization()
    {
        var port = Environment.GetEnvironmentVariable(PortEnvironmentVariable)!;
        var connectionString =
            $"Host=127.0.0.1;Port={port};Database=frameforge_test;Username=postgres;Timeout=5;Command Timeout=15";
        using var data = new ServerTestDirectory();
        await using (var app = CreatePostgreSqlApplication(data, connectionString))
        {
            await app.StartAsync();
            var database = app.Services.GetRequiredService<ServerDatabaseOptions>();
            Assert.Equal(ServerDatabaseProvider.PostgreSql, database.Provider);
            Assert.False(database.SupportsSqliteBackup);

            var factory = app.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
            await using (var context = await factory.CreateDbContextAsync())
            {
                var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
                Assert.Contains("20261209141319_InitialServerCatalog", appliedMigrations);
                Assert.Contains("20261209152500_AddServerAccessControl", appliedMigrations);
                Assert.Contains("20261209160000_AddSharedDocuments", appliedMigrations);
            }

            using var client = ServerTestDirectory.CreateClient(app);
            using var catalog = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
            Assert.Contains("asp-net-core", await catalog.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            var access = await app.Services.GetRequiredService<ServerAccessKeyStore>()
                .CreateAsync("PostgreSQL integration", ["write"], null);
            var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")! with
            {
                Id = "postgres-integration"
            };
            using var publish = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes",
                RecipeLoader.Serialize(recipe), access.Secret);
            Assert.Equal(HttpStatusCode.Created, publish.StatusCode);
            Assert.Equal("\"1\"", publish.Headers.ETag?.Tag);
            using var duplicate = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes",
                RecipeLoader.Serialize(recipe), access.Secret);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

            var updatedRecipe = recipe with { Version = "1.1.0" };
            using var update = await SendAsync(client, HttpMethod.Put,
                "/api/v1/recipes/postgres-integration", RecipeLoader.Serialize(updatedRecipe),
                access.Secret, "\"1\"");
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
            Assert.Equal("\"2\"", update.Headers.ETag?.Tag);

            using var current = await client.GetAsync("/api/v1/recipes/postgres-integration");
            Assert.Equal("\"2\"", current.Headers.ETag?.Tag);
            using (var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync()))
            {
                Assert.Equal("1.1.0", currentJson.RootElement.GetProperty("version").GetString());
            }

            var sync = await client.GetFromJsonAsync<SynchronizationPage>("/api/v1/sync");
            Assert.Contains(sync!.Changes, change =>
                change.Kind == "recipes" && change.Id == "postgres-integration" && change.Revision == 2);

            await using (var context = await factory.CreateDbContextAsync())
            {
                Assert.True(await context.AccessKeys.AnyAsync(key => key.Id == access.Key.Id));
                Assert.True(await context.AuditEntries.CountAsync() >= 4);
            }

            await app.StopAsync();
        }

        await using var restarted = CreatePostgreSqlApplication(data, connectionString);
        await restarted.StartAsync();
        using var restartedClient = ServerTestDirectory.CreateClient(restarted);
        using var persisted = await restartedClient.GetAsync("/api/v1/recipes/postgres-integration");
        Assert.Equal(HttpStatusCode.OK, persisted.StatusCode);
        Assert.Equal("\"2\"", persisted.Headers.ETag?.Tag);
        using var persistedJson = JsonDocument.Parse(await persisted.Content.ReadAsStringAsync());
        Assert.Equal("1.1.0", persistedJson.RootElement.GetProperty("version").GetString());
    }

    private static Microsoft.AspNetCore.Builder.WebApplication CreatePostgreSqlApplication(
        ServerTestDirectory data, string connectionString) =>
        data.CreateApplication(
            "--FrameForge:DatabaseProvider", "PostgreSql",
            "--FrameForge:PostgreSqlConnectionString", connectionString);

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        byte[]? body,
        string? bearer,
        string? etag = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json")
            {
                CharSet = "utf-8"
            };
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (etag is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", etag);
        }

        return await client.SendAsync(request);
    }

    [AttributeUsage(AttributeTargets.Method)]
    private sealed class PostgreSqlFactAttribute : FactAttribute
    {
        public PostgreSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PortEnvironmentVariable)))
            {
                Skip = $"Set {PortEnvironmentVariable} to run the local PostgreSQL integration test.";
            }
        }
    }
}
