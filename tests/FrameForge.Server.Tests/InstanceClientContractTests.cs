using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;
using FrameForge.Server.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FrameForge.Server.Tests;

public sealed class InstanceClientContractTests
{
    [Fact]
    public async Task ClientAuthenticatesSynchronizesTombstonesAndPreservesCacheAfterRevocation()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication("--FrameForge:RequireApiKey", "true");
        await app.StartAsync();
        using var http = ServerTestDirectory.CreateClient(app);
        var keys = app.Services.GetRequiredService<ServerAccessKeyStore>();
        var read = await keys.CreateAsync("client", ["read"], null);
        var write = await keys.CreateAsync("publication", ["write"], null);
        var secrets = new MemorySecrets();
        var cache = Path.Combine(data.DirectoryPath, "client", "instance.json");
        var client = new InstanceClient(secrets, http, cache);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LoginAsync(http.BaseAddress!.AbsoluteUri, "invalid-key"));
        Assert.False(File.Exists(cache));
        Assert.Empty(secrets.Values);

        await client.LoginAsync(http.BaseAddress!.AbsoluteUri, read.Secret);
        var initial = await client.SyncAsync();
        Assert.Contains(ReadDocuments(cache), item => item.Id == "asp-net-core" && item.Kind == "recipes");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", write.Secret);
        using var publication = await http.PostAsJsonAsync("/api/v1/templates",
            new SharedTemplateDefinition(1, "client-contract", "1.0.0", "Contrat client", "asp-net-core", "1.0.0", []));
        Assert.Equal(HttpStatusCode.Created, publication.StatusCode);
        var published = await client.SyncAsync();
        Assert.Equal(initial.Documents + 1, published.Documents);
        Assert.True(published.Cursor > initial.Cursor);
        Assert.Contains(ReadDocuments(cache), item => item.Id == "client-contract" && item.Kind == "templates");

        using var deletion = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/templates/client-contract");
        deletion.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        using var deleted = await http.SendAsync(deletion);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        var synchronized = await client.SyncAsync();
        Assert.Equal(initial.Documents, synchronized.Documents);
        Assert.True(synchronized.Cursor > published.Cursor);
        Assert.DoesNotContain(ReadDocuments(cache), item => item.Id == "client-contract");

        await client.LoginAsync(http.BaseAddress.AbsoluteUri, read.Secret);
        Assert.Equal(synchronized.Cursor, (await client.StatusAsync(testConnection: true))!.Cursor);
        Assert.Single(secrets.Values);
        Assert.DoesNotContain(read.Secret, await File.ReadAllTextAsync(cache), StringComparison.Ordinal);
        await keys.RevokeAsync(read.Key.Id);
        var before = await File.ReadAllBytesAsync(cache);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SyncAsync());
        Assert.Equal(before, await File.ReadAllBytesAsync(cache));
        await client.LogoutAsync();
        Assert.Null(await client.StatusAsync());
        Assert.Empty(secrets.Values);
        Assert.False(File.Exists(cache));
    }

    [Fact]
    public async Task PublicServerCannotBeMistakenForAnAuthenticatedConnection()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var http = ServerTestDirectory.CreateClient(app);
        var key = await app.Services.GetRequiredService<ServerAccessKeyStore>().CreateAsync("lecture", ["read"], null);
        var secrets = new MemorySecrets();
        var cache = Path.Combine(data.DirectoryPath, "client", "instance.json");
        var client = new InstanceClient(secrets, http, cache);

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.LoginAsync(http.BaseAddress!.AbsoluteUri, key.Secret));

        Assert.Empty(secrets.Values);
        Assert.False(File.Exists(cache));
    }

    private static InstanceDocument[] ReadDocuments(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        return JsonSerializer.Deserialize<InstanceDocument[]>(json.RootElement.GetProperty("documents"),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private sealed class MemorySecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];
        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(Values.GetValueOrDefault(key));

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            Values.Remove(key);
            return Task.CompletedTask;
        }
    }
}
