using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FrameForge.Server;
using FrameForge.Server.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FrameForge.Server.Tests;

public sealed class ServerAccessControlTests
{
    [Fact]
    public async Task ConfiguredAuthenticationEnforcesScopesExpirationRevocationAndSecretFreeAudit()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication("--FrameForge:RequireApiKey", "true");
        await app.StartAsync();
        try
        {
            using var client = ServerTestDirectory.CreateClient(app);
            var store = app.Services.GetRequiredService<ServerAccessKeyStore>();
            var readKey = await store.CreateAsync("lecture", ["read"], null);
            var writeKey = await store.CreateAsync("écriture", ["write"], null);
            var expiringKey = await store.CreateAsync("temporaire", ["read"], DateTime.UtcNow.AddMinutes(1));

            using var health = await client.GetAsync("/api/v1/health");
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            using var publicCatalog = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.Unauthorized, publicCatalog.StatusCode);
            Assert.Equal("Bearer", publicCatalog.Headers.WwwAuthenticate.Single().Scheme);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
            using var invalidCredential = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.Unauthorized, invalidCredential.StatusCode);

            SetBearer(client, readKey.Secret);
            using var authorizedCatalog = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.OK, authorizedCatalog.StatusCode);
            using var authorizedOpenApi = await client.GetAsync("/openapi/v1.json");
            Assert.Equal(HttpStatusCode.OK, authorizedOpenApi.StatusCode);
            Assert.True((await store.CheckAccessAsync(readKey.Secret, "write")).Authenticated);
            Assert.False((await store.CheckAccessAsync(readKey.Secret, "write")).Authorized);

            SetBearer(client, writeKey.Secret);
            using var wrongScopeCatalog = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.Forbidden, wrongScopeCatalog.StatusCode);
            Assert.True((await store.CheckAccessAsync(writeKey.Secret, "write")).Authorized);

            SetBearer(client, expiringKey.Secret);
            var factory = app.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
            await using (var context = await factory.CreateDbContextAsync())
            {
                var storedKey = await context.AccessKeys.SingleAsync(key => key.Id == expiringKey.Key.Id);
                storedKey.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
                await context.SaveChangesAsync();
            }

            using var expiredResponse = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.Unauthorized, expiredResponse.StatusCode);

            Assert.True(await store.RevokeAsync(readKey.Key.Id));
            SetBearer(client, readKey.Secret);
            using var revokedResponse = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.Unauthorized, revokedResponse.StatusCode);

            var listedKeys = await store.ListAsync();
            Assert.Contains(listedKeys, key => key.Id == readKey.Key.Id && key.RevokedAtUtc is not null);
            var audit = await factory.CreateDbContextAsync();
            await using (audit)
            {
                var stored = await audit.AccessKeys.AsNoTracking().ToListAsync();
                Assert.All(stored, key =>
                {
                    Assert.DoesNotContain(readKey.Secret, key.TokenHash, StringComparison.Ordinal);
                    Assert.Equal(
                        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(readKey.Secret)))
                            .Equals(key.TokenHash, StringComparison.Ordinal),
                        key.Id == readKey.Key.Id);
                });

                var auditEntries = await audit.AuditEntries.AsNoTracking().ToListAsync();
                Assert.Contains(auditEntries, entry => entry.Action == "authorization.allowed" && entry.Succeeded);
                Assert.Contains(auditEntries, entry => entry.Action == "authorization.denied" && !entry.Succeeded);
                Assert.Contains(auditEntries, entry => entry.Action == "authentication.failed" && !entry.Succeeded);
                Assert.Contains(auditEntries, entry => entry.Action == "key.revoked" && entry.Succeeded);
                Assert.DoesNotContain(readKey.Secret, JsonSerializer.Serialize(auditEntries), StringComparison.Ordinal);
                Assert.DoesNotContain(readKey.Secret, JsonSerializer.Serialize(listedKeys), StringComparison.Ordinal);
            }
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Fact]
    public async Task PublicReadModeRemainsTheDefaultAndIsDocumented()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        try
        {
            using var client = ServerTestDirectory.CreateClient(app);
            using var catalog = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);

            var openApi = await client.GetStringAsync("/openapi/v1.json");
            Assert.Contains("publique", openApi, StringComparison.Ordinal);
            Assert.Contains(ServerApplication.RequireApiKeyConfigurationKey, openApi, StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private static void SetBearer(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
}
