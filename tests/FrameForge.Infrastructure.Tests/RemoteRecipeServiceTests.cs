using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class RemoteRecipeServiceTests
{
    [Fact]
    public async Task PinnedImportAndRealTransactionalGenerationSurviveReopeningWithoutNetworkOrSecrets()
    {
        using var fixture = new Fixture();
        var preview = await fixture.ImportPlan();
        Assert.False(Directory.Exists(fixture.Recipes));
        Assert.Equal(2, preview.Files.Count);
        Assert.All(preview.Files, file => Assert.NotNull(file.Content));
        var pin = await fixture.Service.ImportAsync(preview, true, preview.ConfirmationSha256);
        Assert.Empty(fixture.Store.List()); // No provenance-free discovery by the old generation flow.
        Assert.Equal(pin, fixture.Store.ReadRemotePin(pin).Pin.Id);
        var reopened = fixture.NewService();
        var generation = await reopened.PlanGenerationAsync(pin, "Demo", fixture.Root);
        var result = await reopened.GenerateAsync(generation, true, generation.ConfirmationSha256);
        foreach (var file in generation.Files)
            Assert.Equal(file.Content, await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, file.Path)));
        Assert.Equal(generation.Files.Count, Directory.GetFiles(result.ProjectPath, "*", SearchOption.AllDirectories).Length);
        Assert.False(File.Exists(Path.Combine(fixture.Root, "not-executed")));
        await Assert.ThrowsAsync<IOException>(() => reopened.PlanGenerationAsync(pin, "Demo", fixture.Root));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task BothConsentAndExactExpectedFingerprintAreMandatory(bool confirmed, bool matchingHash)
    {
        using var fixture = new Fixture();
        var preview = await fixture.ImportPlan();
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Service.ImportAsync(
            preview, confirmed, matchingHash ? preview.ConfirmationSha256 : new string('0', 64)));
        Assert.False(Directory.Exists(fixture.Recipes));
    }

    [Theory]
    [InlineData("cursor")]
    [InlineData("whitespace")]
    [InlineData("document")]
    [InlineData("origin")]
    [InlineData("delete")]
    [InlineData("revision")]
    public async Task AnyCacheChangeAfterConfirmationPreviewRefusesImportAndRequiresNewConfirmation(string change)
    {
        using var fixture = new Fixture();
        var preview = await fixture.ImportPlan();
        fixture.Change(change);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            fixture.Service.ImportAsync(preview, true, preview.ConfirmationSha256));
        Assert.False(Directory.Exists(fixture.Recipes));
        if (change is "cursor" or "whitespace")
        {
            var fresh = await fixture.ImportPlan();
            Assert.NotEqual(preview.ConfirmationSha256, fresh.ConfirmationSha256);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                fixture.Service.ImportAsync(fresh, true, preview.ConfirmationSha256));
            await fixture.Service.ImportAsync(fresh, true, fresh.ConfirmationSha256);
        }
    }

    [Fact]
    public async Task SyncNeverAdoptsNewSourceOrMutatesTheImmutableLocalPin()
    {
        using var fixture = new Fixture();
        var preview = await fixture.ImportPlan();
        var pin = await fixture.Service.ImportAsync(preview, true, preview.ConfirmationSha256);
        var paths = fixture.Store.DescribeRemotePinPaths(fixture.Store.ReadRemotePin(pin).Pin);
        var saved = paths.Select(File.ReadAllBytes).ToArray();
        var generation = await fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root);
        fixture.Change("document");
        await Assert.ThrowsAnyAsync<Exception>(() =>
            fixture.Service.GenerateAsync(generation, true, generation.ConfirmationSha256));
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root));
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Demo")));
        for (var index = 0; index < paths.Count; index++) Assert.Equal(saved[index], File.ReadAllBytes(paths[index]));
    }

    [Theory]
    [InlineData("origin")]
    [InlineData("delete")]
    [InlineData("revision")]
    [InlineData("version")]
    public async Task ChangedOrRemovedPinnedSourceBlocksBothOutstandingAndFreshGeneration(string change)
    {
        using var fixture = new Fixture();
        var import = await fixture.ImportPlan();
        var pin = await fixture.Service.ImportAsync(import, true, import.ConfirmationSha256);
        var generation = await fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root);
        fixture.Change(change);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            fixture.Service.GenerateAsync(generation, true, generation.ConfirmationSha256));
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root));
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Demo")));
    }

    [Fact]
    public async Task UnrelatedSyncInvalidatesOutstandingGenerationButAllowsFreshExplicitConfirmationOfSamePin()
    {
        using var fixture = new Fixture();
        var import = await fixture.ImportPlan();
        var pin = await fixture.Service.ImportAsync(import, true, import.ConfirmationSha256);
        var generation = await fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root);
        fixture.Change("cursor");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.GenerateAsync(generation, true, generation.ConfirmationSha256));
        var fresh = await fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root);
        Assert.NotEqual(generation.ConfirmationSha256, fresh.ConfirmationSha256);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.GenerateAsync(fresh, true, generation.ConfirmationSha256));
        await fixture.Service.GenerateAsync(fresh, true, fresh.ConfirmationSha256);
    }

    [Fact]
    public async Task ConcurrentImportHasOneWinnerWithoutPartialPinsOrOverwrite()
    {
        using var fixture = new Fixture();
        var preview = await fixture.ImportPlan();
        async Task<bool> Import(RemoteRecipeService service)
        {
            try { await service.ImportAsync(preview, true, preview.ConfirmationSha256); return true; }
            catch (IOException) { return false; }
        }
        var results = await Task.WhenAll(Task.Run(() => Import(fixture.Service)), Task.Run(() => Import(fixture.NewService())));
        Assert.Single(results, success => success);
        Assert.Equal(preview.Pin, fixture.Store.ReadRemotePin(preview.Pin).Pin.Id);
        Assert.Single(Directory.GetDirectories(Path.Combine(fixture.Recipes, "remote-pins")));
        await Assert.ThrowsAsync<IOException>(() =>
            fixture.Service.ImportAsync(preview, true, preview.ConfirmationSha256));
    }

    [Fact]
    public async Task CompetingSyncUsesTheSameLeaseAndCannotRaceAConfirmedGeneration()
    {
        using var fixture = new Fixture();
        var import = await fixture.ImportPlan();
        var pin = await fixture.Service.ImportAsync(import, true, import.ConfirmationSha256);
        var generation = await fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root);
        var secrets = new GatedSecrets();
        using var http = new HttpClient(new NeverHttp());
        var competing = new InstanceClient(secrets, http, fixture.CachePath);
        var sync = competing.SyncAsync();
        var started = await Task.WhenAny(secrets.Started.Task, sync).WaitAsync(TimeSpan.FromSeconds(10));
        if (started == sync) await sync;
        try
        {
            await Assert.ThrowsAsync<IOException>(() =>
                fixture.Service.GenerateAsync(generation, true, generation.ConfirmationSha256));
            Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Demo")));
        }
        finally
        {
            secrets.Release.SetException(new InvalidOperationException("Fin du double de synchronisation."));
            await Assert.ThrowsAsync<InvalidOperationException>(() => sync);
        }
        await fixture.Service.GenerateAsync(generation, true, generation.ConfirmationSha256);
    }

    [Fact]
    public async Task ConcurrentGenerationsCannotOverwriteOrLeavePartialProjects()
    {
        using var fixture = new Fixture();
        var import = await fixture.ImportPlan();
        var pin = await fixture.Service.ImportAsync(import, true, import.ConfirmationSha256);
        var generation = await fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root);
        async Task<bool> Generate(RemoteRecipeService service)
        {
            try { await service.GenerateAsync(generation, true, generation.ConfirmationSha256); return true; }
            catch (IOException) { return false; }
        }
        var results = await Task.WhenAll(Task.Run(() => Generate(fixture.Service)), Task.Run(() => Generate(fixture.NewService())));
        Assert.Single(results, success => success);
        foreach (var file in generation.Files)
            Assert.Equal(file.Content, File.ReadAllText(Path.Combine(generation.TargetPath, file.Path)));
        Assert.Empty(Directory.GetDirectories(fixture.Root, ".Demo.frameforge-*"));
    }

    [Theory]
    [InlineData("content")]
    [InlineData("whitespace")]
    [InlineData("receipt")]
    [InlineData("link")]
    public async Task PinTamperingIsRejectedBeforeAnyGeneration(string change)
    {
        using var fixture = new Fixture();
        var preview = await fixture.ImportPlan();
        var pin = await fixture.Service.ImportAsync(preview, true, preview.ConfirmationSha256);
        var generation = await fixture.Service.PlanGenerationAsync(pin, "Demo", fixture.Root);
        var paths = fixture.Store.DescribeRemotePinPaths(fixture.Store.ReadRemotePin(pin).Pin);
        switch (change)
        {
            case "content": File.WriteAllText(paths[0], File.ReadAllText(paths[0]).Replace("Hello", "Changed", StringComparison.Ordinal)); break;
            case "whitespace": File.AppendAllText(paths[0], " "); break;
            case "receipt": File.WriteAllText(paths[1], File.ReadAllText(paths[1]).Replace("https://example.invalid/", "https://other.invalid/", StringComparison.Ordinal)); break;
            case "link":
                var copy = Path.Combine(fixture.Root, "copy.json");
                File.Move(paths[0], copy);
                File.CreateSymbolicLink(paths[0], copy);
                break;
        }
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Service.GenerateAsync(generation, true, generation.ConfirmationSha256));
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Demo")));
    }

    [Fact]
    public async Task DuplicateCacheKeysIdentityMismatchAndExternalRecipeAreRejected()
    {
        using var fixture = new Fixture();
        var original = File.ReadAllText(fixture.CachePath);
        File.WriteAllText(fixture.CachePath, original.Replace("\"cursor\":1", "\"cursor\":1,\"cursor\":1", StringComparison.Ordinal));
        await Assert.ThrowsAsync<JsonException>(() => fixture.ImportPlan());
        var cached = fixture.Document();
        using var mismatched = JsonDocument.Parse(cached.Document.GetRawText().Replace(
            "\"id\":\"remote-demo\"", "\"id\":\"mismatch\"", StringComparison.Ordinal));
        fixture.Write([cached with { Document = mismatched.RootElement.Clone() }]);
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.ImportPlan());
        fixture.Write([cached, cached]);
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.ImportPlan());
        fixture.Write([fixture.Document() with { Document = JsonDocument.Parse("""{"url":"https://evil.invalid/recipe.json"}""").RootElement.Clone() }]);
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.ImportPlan());
        Assert.False(Directory.Exists(fixture.Recipes));
    }

    [Fact]
    public async Task CacheAndDestinationLinksAreRefusedWithoutTouchingTheirTargets()
    {
        using var fixture = new Fixture();
        var copy = Path.Combine(fixture.Root, "cache-copy.json");
        File.Move(fixture.CachePath, copy);
        File.CreateSymbolicLink(fixture.CachePath, copy);
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.ImportPlan());
        File.Delete(fixture.CachePath);
        File.Move(copy, fixture.CachePath);
        var link = Path.Combine(fixture.Root, "alias");
        Directory.CreateSymbolicLink(link, fixture.Root);
        await Assert.ThrowsAsync<IOException>(() =>
            fixture.Service.PlanImportAsync("remote-demo", "1.0.0", "Demo", link));
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Demo")));
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Directory.GetCurrentDirectory(), ".remote-recipes-" + Guid.NewGuid().ToString("N"));
        public string CachePath => Path.Combine(Root, "instance.json");
        public string Recipes => Path.Combine(Root, "recipes");
        public LocalFrameworkRecipeStore Store => new(Recipes);
        public RemoteRecipeService Service { get; }
        private readonly NeverHttp handler = new();
        private readonly NeverSecrets secrets = new();
        private readonly HttpClient http;

        public Fixture()
        {
            http = new HttpClient(handler);
            Directory.CreateDirectory(Root);
            Write([Document()]);
            Service = NewService();
        }

        public InstanceDocument Document() => new("recipes", "remote-demo", "1.0.0", 1,
            JsonSerializer.SerializeToElement(new RecipeDefinition(1, "remote-demo", "1.0.0", "remote-demo", "Démo",
                FrameworkSupportLevel.Experimental, [], [new RecipeVariable("projectName", "Nom", true, false)], [],
                new DeclarativeFilesGenerator(), [], [new CreateFileRecipeStep("README.md", "Hello {{projectName}} $(not-executed)")]),
                new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
                }));

        public void Write(IReadOnlyList<InstanceDocument> documents, string origin = "https://example.invalid/", long cursor = 1) =>
            File.WriteAllText(CachePath, JsonSerializer.Serialize(
                new InstanceState(origin, "instance-" + new string('a', 32), cursor, documents),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        public void Change(string change)
        {
            switch (change)
            {
                case "cursor": Write([Document()], cursor: 2); break;
                case "whitespace": File.AppendAllText(CachePath, " "); break;
                case "origin": Write([Document()], "https://other.invalid/"); break;
                case "delete": Write([]); break;
                case "revision": Write([Document() with { Revision = 2 }]); break;
                case "version": Write([Document() with { Version = "2.0.0" }]); break;
                case "document": File.WriteAllText(CachePath, File.ReadAllText(CachePath).Replace("Hello", "Changed", StringComparison.Ordinal)); break;
            }
        }

        public RemoteRecipeService NewService() => new(new InstanceClient(secrets, http, CachePath), Store,
            Path.Combine(AppContext.BaseDirectory, "global.json"));
        public Task<RemoteRecipePreview> ImportPlan() => Service.PlanImportAsync("remote-demo", "1.0.0", "Demo", Root);

        public void Dispose()
        {
            http.Dispose();
            Directory.Delete(Root, recursive: true);
            Assert.Equal(0, handler.Calls);
            Assert.Equal(0, secrets.Calls);
        }
    }

    private sealed class NeverHttp : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("Aucun appel HTTP autorisé.");
        }
    }

    private sealed class NeverSecrets : ISecretStore
    {
        public int Calls { get; private set; }
        private InvalidOperationException UnexpectedCall()
        {
            Calls++;
            return new InvalidOperationException("Trousseau interdit.");
        }
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => throw UnexpectedCall();
        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) => throw UnexpectedCall();
        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) => throw UnexpectedCall();
    }

    private sealed class GatedSecrets : ISecretStore
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<string?> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            Started.SetResult();
            return Release.Task;
        }
        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) => throw new InvalidOperationException();
        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) => throw new InvalidOperationException();
    }
}
