using System.Net;
using System.Text;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class InstanceClientTests
{
    [Theory]
    [InlineData("https://example.com/base", true)]
    [InlineData("http://localhost:5000", true)]
    [InlineData("http://127.0.0.1:5000", true)]
    [InlineData("http://[::1]:5000", true)]
    [InlineData("http://example.com", false)]
    [InlineData("https://user:pass@example.com", false)]
    [InlineData("https://example.com/?secret=x", false)]
    [InlineData("https://example.com/#fragment", false)]
    public void UrlPolicy(string url, bool accepted)
    {
        if (accepted) Assert.NotNull(InstanceClient.ValidateUrl(url));
        else Assert.Throws<ArgumentException>(() => InstanceClient.ValidateUrl(url));
    }

    [Fact]
    public async Task LoginSyncAndLogoutUseNativeStoreContractAndApplyPagesAtomically()
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = request =>
        {
            var token = request.Headers.Authorization?.Parameter;
            if (token != "test-key") return Reply(HttpStatusCode.Unauthorized);
            var query = request.RequestUri!.Query;
            if (query.EndsWith("limit=1", StringComparison.Ordinal)) return Json("{\"nextCursor\":1,\"upperBound\":2,\"hasMore\":true,\"changes\":[]}");
            if (query.Contains("after=0", StringComparison.Ordinal)) return Json("{\"nextCursor\":1,\"upperBound\":2,\"hasMore\":true,\"changes\":[{\"sequence\":1,\"kind\":\"recipes\",\"id\":\"one\",\"version\":\"1.0.0\",\"revision\":1,\"deleted\":false,\"document\":{\"id\":\"one\"}}]}");
            Assert.Contains("until=2", query, StringComparison.Ordinal);
            return Json("{\"nextCursor\":2,\"upperBound\":2,\"hasMore\":false,\"changes\":[{\"sequence\":2,\"kind\":\"recipes\",\"id\":\"one\",\"version\":\"1.0.0\",\"revision\":2,\"deleted\":true,\"document\":null}]}");
        };
        await fixture.Client.LoginAsync("https://example.com/base", "test-key");
        Assert.DoesNotContain("test-key", await File.ReadAllTextAsync(fixture.Path), StringComparison.Ordinal);
        var result = await fixture.Client.SyncAsync();
        Assert.Equal(2, result.Cursor);
        Assert.Equal(0, result.Documents);
        Assert.All(fixture.Handler.Requests, request => Assert.StartsWith("https://example.com/base/api/v1/sync", request.Url, StringComparison.Ordinal));
        await fixture.Client.LogoutAsync();
        Assert.Empty(fixture.Secrets.Values);
        Assert.Null(await fixture.Client.StatusAsync());
    }

    [Fact]
    public async Task PublicOrRedirectedReadCannotProveAuthenticationOrStoreKey()
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = _ => Json("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}");
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Client.LoginAsync("https://example.com", "test-key"));
        Assert.Empty(fixture.Secrets.Values);
        fixture.Handler.Respond = _ => Reply(HttpStatusCode.Redirect);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Client.LoginAsync("https://example.com", "test-key"));
        Assert.Empty(fixture.Secrets.Values);
    }

    [Fact]
    public async Task FailedLoginPreservesPreviousCredentialsAndCache()
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = request => request.Headers.Authorization?.Parameter == "test-key"
            ? Json("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}")
            : Reply(HttpStatusCode.Unauthorized);
        await fixture.Client.LoginAsync("https://example.com", "test-key");
        var saved = await File.ReadAllTextAsync(fixture.Path);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Client.LoginAsync("https://other.example", "wrong-key"));
        Assert.Equal(saved, await File.ReadAllTextAsync(fixture.Path));
        Assert.Equal("test-key", Assert.Single(fixture.Secrets.Values).Value);
        Assert.Equal("https://example.com/", (await fixture.Client.StatusAsync(true))!.Url);
    }

    [Fact]
    public async Task LoginReportsFailedOldSecretCleanupAfterCommittingNewConnection()
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = request => request.Headers.Authorization?.Parameter is "old-key" or "new-key"
            ? Json("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}")
            : Reply(HttpStatusCode.Unauthorized);
        Assert.False((await fixture.Client.LoginAsync("https://example.com", "old-key")).PreviousSecretCleanupFailed);
        var oldId = Assert.Single(fixture.Secrets.Values).Key;
        using var cancellation = new CancellationTokenSource();
        fixture.Secrets.OnDelete = (key, token) =>
        {
            Assert.Equal(oldId, key);
            Assert.False(token.CanBeCanceled);
            cancellation.Cancel();
            throw new IOException("valeur sensible à ne pas afficher");
        };
        var result = await fixture.Client.LoginAsync("https://other.example", "new-key", cancellation.Token);
        Assert.True(result.PreviousSecretCleanupFailed);
        Assert.Equal(2, fixture.Secrets.Values.Count);
        Assert.Equal("https://other.example/", (await fixture.Client.StatusAsync(true))!.Url);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedSaveKeepsPreviousConnectionAndAttemptsNewSecretRollback(bool rollbackFails)
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = request => request.Headers.Authorization?.Parameter is "old-key" or "new-key"
            ? Json("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}")
            : Reply(HttpStatusCode.Unauthorized);
        await fixture.Client.LoginAsync("https://example.com", "old-key");
        var originalState = await File.ReadAllTextAsync(fixture.Path);
        var oldId = Assert.Single(fixture.Secrets.Values).Key;
        using var cancellation = new CancellationTokenSource();
        fixture.Secrets.OnSet = (_, _, _) => { cancellation.Cancel(); return Task.CompletedTask; };
        fixture.Secrets.OnDelete = (key, token) =>
        {
            Assert.NotEqual(oldId, key);
            Assert.False(token.CanBeCanceled);
            if (rollbackFails) throw new IOException("secret inattendu");
            return Task.CompletedTask;
        };
        if (rollbackFails)
        {
            var error = await Assert.ThrowsAsync<InstanceLoginRollbackException>(() =>
                fixture.Client.LoginAsync("https://other.example", "new-key", cancellation.Token));
            Assert.DoesNotContain("secret inattendu", error.Message);
        }
        else
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                fixture.Client.LoginAsync("https://other.example", "new-key", cancellation.Token));
        }
        Assert.Equal(originalState, await File.ReadAllTextAsync(fixture.Path));
        Assert.Equal(rollbackFails ? 2 : 1, fixture.Secrets.Values.Count);
        Assert.Equal("old-key", fixture.Secrets.Values[oldId]);
        Assert.Equal("https://example.com/", (await fixture.Client.StatusAsync(true))!.Url);
    }

    [Fact]
    public async Task SaveFailureRollsBackNewSecretAndDoesNotTouchPreviousCache()
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = request => request.Headers.Authorization?.Parameter is "old-key" or "new-key"
            ? Json("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}")
            : Reply(HttpStatusCode.Unauthorized);
        await fixture.Client.LoginAsync("https://example.com", "old-key");
        var originalState = await File.ReadAllTextAsync(fixture.Path);
        var oldId = Assert.Single(fixture.Secrets.Values).Key;
        var backup = fixture.Path + ".backup";
        fixture.Secrets.OnSet = (_, _, _) =>
        {
            File.Move(fixture.Path, backup);
            File.CreateSymbolicLink(fixture.Path, backup);
            return Task.CompletedTask;
        };
        try
        {
            await Assert.ThrowsAsync<IOException>(() => fixture.Client.LoginAsync("https://other.example", "new-key"));
            Assert.Equal(originalState, await File.ReadAllTextAsync(backup));
            Assert.Equal(oldId, Assert.Single(fixture.Secrets.Values).Key);
        }
        finally
        {
            File.Delete(fixture.Path);
            File.Move(backup, fixture.Path);
        }
        Assert.Equal("https://example.com/", (await fixture.Client.StatusAsync(true))!.Url);
    }

    [Fact]
    public async Task StreamedOversizeResponseWithoutLengthIsRejected()
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = request =>
        {
            if (request.Headers.Authorization?.Parameter != "test-key") return Reply(HttpStatusCode.Unauthorized);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new NonSeekableStream(new byte[262145]))
            };
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Client.LoginAsync("https://example.com", "test-key"));
        Assert.Empty(fixture.Secrets.Values);
    }

    [Fact]
    public async Task FailedSecondPageRetainsFirstPageAndRejectsOversize()
    {
        using var fixture = new Fixture();
        fixture.Handler.Respond = request =>
        {
            if (request.Headers.Authorization?.Parameter != "test-key") return Reply(HttpStatusCode.Unauthorized);
            var query = request.RequestUri!.Query;
            if (query.EndsWith("limit=1", StringComparison.Ordinal)) return Json("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}");
            if (query.Contains("after=0", StringComparison.Ordinal)) return Json("{\"nextCursor\":1,\"upperBound\":2,\"hasMore\":true,\"changes\":[{\"sequence\":1,\"kind\":\"templates\",\"id\":\"one\",\"version\":\"1.0.0\",\"revision\":1,\"deleted\":false,\"document\":{}}]}");
            return Json(new string('x', 262145));
        };
        await fixture.Client.LoginAsync("https://example.com", "test-key");
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Client.SyncAsync());
        var status = await fixture.Client.StatusAsync();
        Assert.Equal(1, status!.Cursor);
        Assert.Equal(1, status.Documents);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(fixture.Path));
        Assert.Equal(1, json.RootElement.GetProperty("documents").GetArrayLength());
    }

    [Fact]
    public async Task LinkedAncestorIsRejectedBeforeCreatingMissingDirectory()
    {
        var root = System.IO.Path.Combine(Directory.GetCurrentDirectory(), $"instance-links-{Guid.NewGuid():N}");
        var target = System.IO.Path.Combine(root, "target");
        var link = System.IO.Path.Combine(root, "link");
        Directory.CreateDirectory(target);
        try
        {
            Directory.CreateSymbolicLink(link, target);
            var client = new InstanceClient(new MemorySecrets(), new HttpClient(new Handler()),
                System.IO.Path.Combine(link, "missing", "instance.json"));
            await Assert.ThrowsAsync<IOException>(() => client.StatusAsync());
            Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        }
        finally { TestCleanup.DeleteDirectory(root); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LockSymlinkIsNeverFollowed(bool targetExists)
    {
        var root = System.IO.Path.Combine(Directory.GetCurrentDirectory(), $"instance-lock-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var target = System.IO.Path.Combine(root, "target");
            if (targetExists) await File.WriteAllTextAsync(target, "préservé");
            var path = System.IO.Path.Combine(root, "instance.json");
            File.CreateSymbolicLink(path + ".lock", target);
            var client = new InstanceClient(new MemorySecrets(), new HttpClient(new Handler()), path);
            await Assert.ThrowsAsync<IOException>(() => client.StatusAsync());
            if (targetExists) Assert.Equal("préservé", await File.ReadAllTextAsync(target));
            else Assert.False(File.Exists(target));
        }
        finally { TestCleanup.DeleteDirectory(root); }
    }

    [Fact]
    public void LeaseExcludesConcurrentAccessAndCanBeReopened()
    {
        var root = System.IO.Path.Combine(Directory.GetCurrentDirectory(), $"instance-lease-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var path = System.IO.Path.Combine(root, "instance.lock");
            using (InstanceLease.Open(path))
            {
                Assert.Throws<IOException>(() => InstanceLease.Open(path));
            }
            using var reopened = InstanceLease.Open(path);
        }
        finally { TestCleanup.DeleteDirectory(root); }
    }

    private static HttpResponseMessage Reply(HttpStatusCode status) => new(status);
    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class Fixture : IDisposable
    {
        private readonly string directory = System.IO.Path.Combine(Directory.GetCurrentDirectory(), $"instance-test-{Guid.NewGuid():N}");
        public string Path => System.IO.Path.Combine(directory, "instance.json");
        public MemorySecrets Secrets { get; } = new();
        public Handler Handler { get; } = new();
        public InstanceClient Client { get; }
        public Fixture() => Client = new InstanceClient(Secrets, new HttpClient(Handler), Path);
        public void Dispose() { if (Directory.Exists(directory)) TestCleanup.DeleteDirectory(directory); }
    }

    private sealed class Handler : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => Reply(HttpStatusCode.InternalServerError);
        public List<(string Url, string? Token)> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.Parameter));
            return Task.FromResult(Respond(request));
        }
    }

    private sealed class MemorySecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];
        public Func<string, string, CancellationToken, Task>? OnSet { get; set; }
        public Func<string, CancellationToken, Task>? OnDelete { get; set; }
        public async Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            Values[key] = value;
            if (OnSet is not null) await OnSet(key, value, cancellationToken);
        }
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(Values.GetValueOrDefault(key));
        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            if (OnDelete is not null) await OnDelete(key, cancellationToken);
            Values.Remove(key);
        }
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
    }
}
