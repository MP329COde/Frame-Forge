using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FrameForge.Core;
using FrameForge.Server.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace FrameForge.Server.Tests;

public sealed class SharedDocumentTests
{
    [Fact]
    public void MigrationSnapshotMatchesRuntimeModel()
    {
        using var context = new ServerDbContext(new DbContextOptionsBuilder<ServerDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        var snapshot = context.GetService<IMigrationsAssembly>().ModelSnapshot!;
        var model = context.GetService<IDesignTimeModel>().Model;
        var differ = context.GetService<IMigrationsModelDiffer>();
        var old = context.GetService<IModelRuntimeInitializer>().Initialize(snapshot.Model, designTime: true);
        Assert.Empty(differ.GetDifferences(old.GetRelationalModel(), model.GetRelationalModel()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryMutationRequiresAnActiveWriteKeyEvenWithPublicReads(bool privateReads)
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication("--FrameForge:RequireApiKey", privateReads.ToString());
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        var keys = app.Services.GetRequiredService<ServerAccessKeyStore>();
        var read = await keys.CreateAsync("lecture", ["read"], null);
        var write = await keys.CreateAsync("publication", ["write"], null);
        var expired = await keys.CreateAsync("expire", ["write"], DateTime.UtcNow.AddMinutes(1));
        var factory = app.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
        await using (var context = await factory.CreateDbContextAsync())
        {
            (await context.AccessKeys.SingleAsync(key => key.Id == expired.Key.Id)).ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await context.SaveChangesAsync();
        }

        foreach (var collection in new[] { "recipes", "templates" })
        {
            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            {
                var path = $"/api/v1/{collection}" + (method == HttpMethod.Post ? "" : "/rights");
                foreach (var (secret, expected) in new (string?, HttpStatusCode)[]
                {
                    (null, HttpStatusCode.Unauthorized), ("invalid", HttpStatusCode.Unauthorized),
                    (read.Secret, HttpStatusCode.Forbidden), (expired.Secret, HttpStatusCode.Unauthorized)
                })
                {
                    using var response = await SendAsync(client, method, path, "{}", secret, "\"1\"");
                    Assert.Equal(expected, response.StatusCode);
                }

                using var allowed = await SendAsync(client, method, path, "{}", write.Secret);
                Assert.Equal(method == HttpMethod.Post ? HttpStatusCode.BadRequest : (HttpStatusCode)428, allowed.StatusCode);
            }
        }

        foreach (var path in new[]
        {
            "/api/v1/templates", "/api/v1/recipes", "/api/v1/recipes/react",
            "/api/v1/recipes/react/versions", "/api/v1/recipes/react/versions/1.0.0", "/api/v1/sync"
        })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(privateReads ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, response.StatusCode);
            using var authorized = await SendAsync(client, HttpMethod.Get, path, null, read.Secret);
            Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
            using var wrongScope = await SendAsync(client, HttpMethod.Get, path, null, write.Secret);
            Assert.Equal(privateReads ? HttpStatusCode.Forbidden : HttpStatusCode.OK, wrongScope.StatusCode);
        }

        Assert.True(await keys.RevokeAsync(write.Key.Id));
        using var revoked = await SendAsync(client, HttpMethod.Post, "/api/v1/templates", Template("rights"), write.Secret);
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        await using var verify = await factory.CreateDbContextAsync();
        Assert.Equal(RecipeCatalog.LoadEmbedded().Recipes.Count, await verify.DocumentHeads.CountAsync());
    }

    [Theory]
    [InlineData("recipes")]
    [InlineData("templates")]
    public async Task PublicationIsExplicitVersionedConditionalAndPersistent(string collection)
    {
        using var data = new ServerTestDirectory();
        await using (var app = data.CreateApplication())
        {
            await app.StartAsync();
            using var client = ServerTestDirectory.CreateClient(app);
            var key = await WriteKeyAsync(app.Services);
            var path = $"/api/v1/{collection}";
            var body = collection == "recipes" ? Recipe("published") : Template("published");
            using var created = await SendAsync(client, HttpMethod.Post, path, body, key);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.Equal($"{path}/published", created.Headers.Location!.OriginalString);
            Assert.Equal("\"1\"", created.Headers.ETag!.Tag);
            using var duplicate = await SendAsync(client, HttpMethod.Post, path, body, key);
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            using var missing = await SendAsync(client, HttpMethod.Put, $"{path}/missing",
                collection == "recipes" ? Recipe("missing") : Template("missing"), key, "\"1\"");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            using var mismatch = await SendAsync(client, HttpMethod.Put, $"{path}/other", body, key, "\"1\"");
            Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
            var next = collection == "recipes" ? Recipe("published", "1.1.0") : Template("published", "1.1.0");
            using var noCondition = await SendAsync(client, HttpMethod.Put, $"{path}/published", next, key);
            Assert.Equal((HttpStatusCode)428, noCondition.StatusCode);
            using var stale = await SendAsync(client, HttpMethod.Put, $"{path}/published", next, key, "\"2\"");
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
            using var reused = await SendAsync(client, HttpMethod.Put, $"{path}/published", body, key, "\"1\"");
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
            using var updated = await SendAsync(client, HttpMethod.Put, $"{path}/published", next, key, "\"1\"");
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
            Assert.Equal("\"2\"", updated.Headers.ETag!.Tag);
            var historical = await client.GetStringAsync($"{path}/published/versions/1.0.0");
            Assert.Equal("1.0.0", JsonNode.Parse(historical)!["version"]!.GetValue<string>());
            using var latest = await client.GetAsync($"{path}/PUBLISHED");
            Assert.Equal("\"2\"", latest.Headers.ETag!.Tag);
            var versions = await client.GetFromJsonAsync<DocumentVersion[]>($"{path}/published/versions");
            Assert.Equal(new[] { "1.0.0", "1.1.0" }, versions!.Select(version => version.Version));
            await app.StopAsync();
        }

        await using var restarted = data.CreateApplication();
        await restarted.StartAsync();
        using var restartedClient = ServerTestDirectory.CreateClient(restarted);
        var secret = await WriteKeyAsync(restarted.Services);
        var currentPath = $"/api/v1/{collection}/published";
        using var persisted = await restartedClient.GetAsync(currentPath);
        Assert.Equal("\"2\"", persisted.Headers.ETag!.Tag);
        using var deleted = await SendAsync(restartedClient, HttpMethod.Delete, currentPath, null, secret, "\"2\"");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal("\"3\"", deleted.Headers.ETag!.Tag);
        using var absent = await restartedClient.GetAsync(currentPath);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        var listed = await restartedClient.GetStringAsync($"/api/v1/{collection}");
        Assert.DoesNotContain("\"id\":\"published\"", listed, StringComparison.Ordinal);
        using var immutable = await restartedClient.GetAsync($"{currentPath}/versions/1.0.0");
        Assert.Equal(HttpStatusCode.OK, immutable.StatusCode);
        using var recreate = await SendAsync(restartedClient, HttpMethod.Post, $"/api/v1/{collection}",
            collection == "recipes" ? Recipe("published") : Template("published"), secret);
        Assert.Equal(HttpStatusCode.Conflict, recreate.StatusCode);
    }

    [Fact]
    public async Task SeparateServerInstancesCannotOverwriteTheSameRevisionOrCreateTheSameId()
    {
        using var data = new ServerTestDirectory();
        await using var first = data.CreateApplication();
        await using var second = data.CreateApplication();
        await first.StartAsync();
        await second.StartAsync();
        using var one = ServerTestDirectory.CreateClient(first);
        using var two = ServerTestDirectory.CreateClient(second);
        var key = await WriteKeyAsync(first.Services);
        var creates = await Task.WhenAll(
            SendAsync(one, HttpMethod.Post, "/api/v1/recipes", Recipe("race"), key),
            SendAsync(two, HttpMethod.Post, "/api/v1/recipes", Recipe("race"), key));
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, creates.Select(r => r.StatusCode).Order());
        foreach (var response in creates) response.Dispose();
        var updates = await Task.WhenAll(
            SendAsync(one, HttpMethod.Put, "/api/v1/recipes/race", Recipe("race", "1.1.0"), key, "\"1\""),
            SendAsync(two, HttpMethod.Put, "/api/v1/recipes/race", Recipe("race", "1.2.0"), key, "\"1\""));
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.PreconditionFailed }, updates.Select(r => r.StatusCode).Order());
        foreach (var response in updates) response.Dispose();
        var factory = first.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
        await using var context = await factory.CreateDbContextAsync();
        Assert.Equal(2, await context.DocumentVersions.CountAsync(v => v.Id == "race"));
        Assert.Equal(2, await context.DocumentChanges.CountAsync(v => v.Id == "race"));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("nested-duplicate")]
    [InlineData("case")]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("schema")]
    [InlineData("number-enum")]
    [InlineData("unsafe-path")]
    [InlineData("shell")]
    [InlineData("framework")]
    [InlineData("modules")]
    [InlineData("depth")]
    [InlineData("trailing")]
    [InlineData("comment")]
    [InlineData("recipe-limit")]
    public async Task RecipeJsonIsStrictAndInvalidRequestsLeaveNoVersionsOrChanges(string invalid)
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        var json = JsonNode.Parse(Recipe("invalid"))!.AsObject();
        string? raw = null;
        switch (invalid)
        {
            case "unknown": json["script"] = "touch forbidden"; break;
            case "duplicate": raw = Recipe("invalid").Replace("\"id\":", "\"id\":\"other\",\"id\":", StringComparison.Ordinal); break;
            case "nested-duplicate":
                raw = Recipe("invalid").Replace("\"kind\":", "\"kind\":\"dotnet-template\",\"kind\":", StringComparison.Ordinal); break;
            case "case": json["Name"] = json["name"]!.DeepClone(); json.Remove("name"); break;
            case "missing": json.Remove("variables"); break;
            case "null": json["steps"] = null; break;
            case "schema": json["schemaVersion"] = 2; break;
            case "number-enum": json["supportLevel"] = 1; break;
            case "unsafe-path": json["steps"] = JsonNode.Parse("""[{"kind":"create-file","filePath":"../escaped","content":"x"}]"""); break;
            case "shell": json["steps"] = JsonNode.Parse("""[{"kind":"run-executable","tool":"sh","arguments":["-c","touch forbidden"],"timeoutSeconds":1,"requiresNetwork":false}]"""); break;
            case "framework": json["frameworkId"] = "missing"; break;
            case "modules": json["modules"] = JsonNode.Parse("""["missing"]"""); break;
            case "depth": raw = new string('[', 33) + "0" + new string(']', 33); break;
            case "trailing": raw = Recipe("invalid") + "{}"; break;
            case "comment": raw = "/* commentaire */" + Recipe("invalid"); break;
            case "recipe-limit":
                json["steps"] = new JsonArray(Enumerable.Range(0, 101).Select(index =>
                    (JsonNode)new JsonObject { ["kind"] = "create-file", ["filePath"] = $"file{index}.txt", ["content"] = "" }).ToArray());
                break;
        }

        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes", raw ?? json.ToJsonString(),
            await WriteKeyAsync(app.Services));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var factory = app.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
        await using var context = await factory.CreateDbContextAsync();
        Assert.False(await context.DocumentHeads.AnyAsync(item => item.Id == "invalid"));
        Assert.Equal(RecipeCatalog.LoadEmbedded().Recipes.Count, await context.DocumentChanges.CountAsync());
    }

    [Theory]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"missing","recipeVersion":"1.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"9.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":["missing"]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":["tests","tests"]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":null}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[],"execute":true}""")]
    [InlineData("""{"schemaVersion":1,"id":"Model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model\n","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0\n","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":["db"]}""")]
    [InlineData("""{"schemaVersion":1,"schemaVersion":1,"id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[]}""")]
    [InlineData("""{"schemaVersion":"1","id":"model","version":"1.0.0","name":"Modèle","recipeId":"react","recipeVersion":"1.0.0","moduleIds":[]}""")]
    public async Task TemplatesValidateRequiredFieldsAndPinnedRecipeAndModuleReferences(string json)
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/templates", json,
            await WriteKeyAsync(app.Services));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ListsAndHistoryRespectRequestedPaginationAndModelsAcceptCompatibleModules()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        var key = await WriteKeyAsync(app.Services);
        foreach (var id in new[] { "a-model", "b-model", "c-model" })
        {
            using var created = await SendAsync(client, HttpMethod.Post, "/api/v1/templates",
                Template(id).Replace("\"moduleIds\":[]", "\"moduleIds\":[\"db\"]", StringComparison.Ordinal), key);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        var models = await client.GetFromJsonAsync<SharedTemplateDefinition[]>("/api/v1/templates?offset=1&limit=1");
        Assert.Equal("b-model", Assert.Single(models!).Id);
        var recipes = await client.GetFromJsonAsync<JsonElement[]>("/api/v1/recipes?offset=1&limit=1");
        Assert.Equal(RecipeCatalog.LoadEmbedded().Recipes[1].Id, Assert.Single(recipes!).GetProperty("id").GetString());
        using var updated = await SendAsync(client, HttpMethod.Put, "/api/v1/templates/b-model",
            Template("b-model", "1.1.0"), key, "\"1\"");
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var history = await client.GetFromJsonAsync<DocumentVersion[]>("/api/v1/templates/b-model/versions?offset=1&limit=1");
        Assert.Equal("1.1.0", Assert.Single(history!).Version);
        using var builtinCollision = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes", Recipe("asp-net-core"), key);
        Assert.Equal(HttpStatusCode.Conflict, builtinCollision.StatusCode);
    }

    [Fact]
    public async Task CanonicalJsonExpansionIsBoundedEvenWhenTheRawBodyFits()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")! with
        {
            Id = "expanded",
            Steps = [new CreateFileRecipeStep("large.txt", new string('é', 20_000))]
        };
        var json = Encoding.UTF8.GetString(RecipeLoader.Serialize(recipe))
            .Replace("\\u00E9", "é", StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(json) < 65_536);
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes", json,
            await WriteKeyAsync(app.Services));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SynchronizationHasStableBoundsOrderedChangesAndPersistentTombstones()
    {
        using var data = new ServerTestDirectory();
        long finalCursor;
        await using (var app = data.CreateApplication())
        {
            await app.StartAsync();
            using var client = ServerTestDirectory.CreateClient(app);
            var key = await WriteKeyAsync(app.Services);
            var initial = await client.GetFromJsonAsync<SynchronizationPage>("/api/v1/sync?limit=1");
            Assert.Single(initial!.Changes);
            Assert.True(initial.HasMore);
            var sequence = initial.NextCursor;
            var snapshot = initial.UpperBound;
            using var publish = await SendAsync(client, HttpMethod.Post, "/api/v1/templates", Template("sync-model"), key);
            Assert.Equal(HttpStatusCode.Created, publish.StatusCode);
            while (sequence < snapshot)
            {
                var page = await client.GetFromJsonAsync<SynchronizationPage>($"/api/v1/sync?after={sequence}&until={snapshot}&limit=1");
                Assert.Single(page!.Changes);
                Assert.Equal(snapshot, page.UpperBound);
                Assert.True(page.NextCursor > sequence);
                Assert.DoesNotContain(page.Changes, change => change.Id == "sync-model");
                sequence = page.NextCursor;
            }

            var current = await client.GetFromJsonAsync<SynchronizationPage>($"/api/v1/sync?after={snapshot}");
            var creation = Assert.Single(current!.Changes);
            Assert.Equal("templates", creation.Kind);
            Assert.False(creation.Deleted);
            Assert.Equal("sync-model", creation.Document!.Value.GetProperty("id").GetString());
            using var update = await SendAsync(client, HttpMethod.Put, "/api/v1/templates/sync-model",
                Template("sync-model", "1.1.0"), key, "\"1\"");
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
            using var deletion = await SendAsync(client, HttpMethod.Delete, "/api/v1/templates/sync-model", null, key, "\"2\"");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
            var changes = await client.GetFromJsonAsync<SynchronizationPage>($"/api/v1/sync?after={snapshot}");
            Assert.Equal(new long[] { 1, 2, 3 }, changes!.Changes.Select(change => change.Revision));
            Assert.Equal("1.0.0", changes.Changes[0].Document!.Value.GetProperty("version").GetString());
            Assert.Equal("1.1.0", changes.Changes[1].Document!.Value.GetProperty("version").GetString());
            Assert.True(changes.Changes[2].Deleted);
            Assert.Null(changes.Changes[2].Document);
            Assert.Equal(changes.Changes.OrderBy(change => change.Sequence), changes.Changes);
            Assert.False(changes.HasMore);
            Assert.Equal(changes.UpperBound, changes.NextCursor);
            finalCursor = changes.NextCursor;
            await app.StopAsync();
        }

        await using var restarted = data.CreateApplication();
        await restarted.StartAsync();
        using var restartedClient = ServerTestDirectory.CreateClient(restarted);
        var noChanges = await restartedClient.GetFromJsonAsync<SynchronizationPage>($"/api/v1/sync?after={finalCursor}");
        Assert.Empty(noChanges!.Changes);
        Assert.False(noChanges.HasMore);
        Assert.Equal(finalCursor, noChanges.NextCursor);
        var persisted = await restartedClient.GetFromJsonAsync<SynchronizationPage>($"/api/v1/sync?after={finalCursor - 1}");
        Assert.True(Assert.Single(persisted!.Changes).Deleted);
    }

    [Theory]
    [InlineData("/api/v1/recipes?limit=0")]
    [InlineData("/api/v1/recipes?limit=101")]
    [InlineData("/api/v1/templates?limit=9223372036854775808")]
    [InlineData("/api/v1/templates?offset=100001")]
    [InlineData("/api/v1/templates?limit=1&limit=2")]
    [InlineData("/api/v1/templates?unknown=1")]
    [InlineData("/api/v1/recipes/react/versions?offset=-1")]
    [InlineData("/api/v1/sync?limit=101")]
    [InlineData("/api/v1/sync?limit=0")]
    [InlineData("/api/v1/sync?after=-1")]
    [InlineData("/api/v1/sync?after=9223372036854775807")]
    [InlineData("/api/v1/sync?after=2&until=1")]
    [InlineData("/api/v1/sync?until=999999")]
    [InlineData("/api/v1/sync?after=1&after=2")]
    [InlineData("/api/v1/sync?cursor=garbage")]
    public async Task ReadPaginationAndSyncRejectInvalidOrAmbiguousBounds(string path)
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SizeLimitsCoverContentLengthChunkedRequestsAndSerializedSyncBytes()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        var key = await WriteKeyAsync(app.Services);
        var json = JsonNode.Parse(Recipe("large"))!.AsObject();
        json["steps"] = JsonNode.Parse("""[{"kind":"create-file","filePath":"large.txt","content":""},{"kind":"create-file","filePath":"second.txt","content":""}]""");
        json["steps"]![0]!["content"] = new string('a', 32_000);
        json["steps"]![1]!["content"] = new string('a', 65_536 - Encoding.UTF8.GetByteCount(json.ToJsonString()));
        var exact = json.ToJsonString();
        Assert.Equal(65_536, Encoding.UTF8.GetByteCount(exact));
        using var accepted = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes", exact, key);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        using var tooLarge = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes", exact + " ", key);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
        using var chunked = new HttpRequestMessage(HttpMethod.Post, "/api/v1/recipes")
        {
            Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(exact + " ")))
        };
        chunked.Headers.TransferEncodingChunked = true;
        chunked.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        chunked.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var rejectedChunked = await client.SendAsync(chunked);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, rejectedChunked.StatusCode);
        var baseline = await client.GetFromJsonAsync<SynchronizationPage>("/api/v1/sync");
        for (var index = 0; index < 5; index++)
        {
            var body = exact.Replace("\"id\":\"large\"", $"\"id\":\"large-{index}\"", StringComparison.Ordinal)
                .Replace(new string('a', 10), new string('a', 8), StringComparison.Ordinal);
            using var publish = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes", body, key);
            Assert.Equal(HttpStatusCode.Created, publish.StatusCode);
        }

        var cursor = baseline!.NextCursor;
        var received = new List<DocumentChange>();
        var pageCount = 0;
        bool more;
        do
        {
            using var response = await client.GetAsync($"/api/v1/sync?after={cursor}&limit=100");
            var bytes = await response.Content.ReadAsByteArrayAsync();
            Assert.True(bytes.Length <= 262_144);
            var page = JsonSerializer.Deserialize<SynchronizationPage>(bytes, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.NotEmpty(page.Changes);
            Assert.True(page.NextCursor > cursor);
            received.AddRange(page.Changes);
            cursor = page.NextCursor;
            more = page.HasMore;
            pageCount++;
        } while (more);
        Assert.Equal(5, received.Count);
        Assert.True(pageCount > 1);
        Assert.Equal(5, received.Select(change => change.Sequence).Distinct().Count());
    }

    [Theory]
    [InlineData("*")]
    [InlineData("W/\"1\"")]
    [InlineData("\"1\", \"2\"")]
    [InlineData("\"01\"")]
    [InlineData("\"-1\"")]
    [InlineData("1")]
    public async Task UpdatesRejectWildcardWeakOrAmbiguousPreconditions(string condition)
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        using var response = await SendAsync(client, HttpMethod.Put, "/api/v1/recipes/asp-net-core",
            Recipe("asp-net-core", "1.1.0"), await WriteKeyAsync(app.Services), condition);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("text/plain", null)]
    [InlineData("application/json; charset=utf-16", null)]
    [InlineData("application/json", "gzip")]
    public async Task PublicationsRequireUncompressedUtf8Json(string contentType, string? encoding)
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/templates")
        {
            Content = new StringContent(Template("encoding"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await WriteKeyAsync(app.Services));
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        if (encoding is not null) request.Content.Headers.ContentEncoding.Add(encoding);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task PublishedOperationsRemainDataAndNeverGenerateFilesOrExecuteProcesses()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        var marker = Path.Combine(data.DirectoryPath, "must-not-exist");
        var baseRecipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
        var recipe = baseRecipe with
        {
            Id = "inert",
            RequiredTools = [.. baseRecipe.RequiredTools, new RecipeToolRequirement(RecipeTool.Git, [])],
            Steps =
            [
                new CreateFileRecipeStep("must-not-exist.txt", "Aucun fichier créé"),
                new RunExecutableRecipeStep(RecipeTool.Git, ["init", "--bare", marker], 1, false),
                new InitializeGitRecipeStep()
            ]
        };
        var key = await WriteKeyAsync(app.Services);
        using var published = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes",
            Encoding.UTF8.GetString(RecipeLoader.Serialize(recipe)), key);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        using var template = await SendAsync(client, HttpMethod.Post, "/api/v1/templates",
            Template("inert-model").Replace("\"recipeId\":\"asp-net-core\"", "\"recipeId\":\"inert\"", StringComparison.Ordinal), key);
        Assert.Equal(HttpStatusCode.Created, template.StatusCode);
        using var read = await client.GetAsync("/api/v1/recipes/inert");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var sync = await client.GetAsync("/api/v1/sync");
        Assert.Equal(HttpStatusCode.OK, sync.StatusCode);
        using var unsupported = await SendAsync(client, HttpMethod.Post, "/api/v1/recipes/inert/execute", "{}", key);
        Assert.Equal(HttpStatusCode.NotFound, unsupported.StatusCode);
        Assert.False(Directory.Exists(marker));
        Assert.Empty(Directory.GetFiles(data.DirectoryPath, "must-not-exist.txt", SearchOption.AllDirectories));
        Assert.False(File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "must-not-exist.txt")));
        Assert.False(Directory.Exists(Path.Combine(data.DirectoryPath, "inert")));
    }

    [Fact]
    public async Task SharedReadAndWriteRoutesUseTheExistingIpRateLimit()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        using var client = ServerTestDirectory.CreateClient(app);
        var key = await WriteKeyAsync(app.Services);
        for (var index = 0; index < 120; index++)
        {
            using var response = await client.GetAsync(index % 2 == 0 ? "/api/v1/templates" : "/api/v1/sync");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var blockedWrite = await SendAsync(client, HttpMethod.Post, "/api/v1/templates", Template("limited"), key);
        Assert.Equal(HttpStatusCode.TooManyRequests, blockedWrite.StatusCode);
        using var blockedHealth = await client.GetAsync("/api/v1/health");
        Assert.Equal(HttpStatusCode.TooManyRequests, blockedHealth.StatusCode);
        var factory = app.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
        await using var context = await factory.CreateDbContextAsync();
        Assert.False(await context.DocumentHeads.AnyAsync(item => item.Id == "limited"));
    }

    [Fact]
    public async Task ExistingDatabaseUpgradePreservesKeysCatalogAndImportsVersionsOnlyOnce()
    {
        using var data = new ServerTestDirectory();
        Directory.CreateDirectory(data.DirectoryPath);
        var options = new DbContextOptionsBuilder<ServerDbContext>()
            .UseSqlite($"Data Source={Path.Combine(data.DirectoryPath, "frameforge-server.db")}").Options;
        string secret;
        await using (var old = new ServerDbContext(options))
        {
            await old.GetService<IMigrator>().MigrateAsync("20261209152500_AddServerAccessControl");
            var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
            old.Frameworks.Add(new StoredFramework { Id = recipe.FrameworkId, Json = "{}", Position = 0 });
            old.Recipes.Add(new StoredRecipe
            {
                Id = recipe.Id,
                FrameworkId = recipe.FrameworkId,
                Version = recipe.Version,
                Position = 0,
                Json = Encoding.UTF8.GetString(RecipeLoader.Serialize(recipe))
            });
            old.CatalogImports.Add(new CatalogImport { Source = "bundled-catalog", ImportedAtUtc = DateTime.UtcNow });
            await old.SaveChangesAsync();
            secret = (await new ServerAccessKeyStore(new PooledDbContextFactory<ServerDbContext>(options))
                .CreateAsync("avant migration", ["write"], null)).Secret;
        }

        await using (var app = data.CreateApplication())
        {
            await app.StartAsync();
            using var client = ServerTestDirectory.CreateClient(app);
            using var updated = await SendAsync(client, HttpMethod.Put, "/api/v1/recipes/asp-net-core",
                Recipe("asp-net-core", "1.1.0"), secret, "\"1\"");
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
            await app.StopAsync();
        }

        await using var restarted = data.CreateApplication();
        await restarted.StartAsync();
        using var restartedClient = ServerTestDirectory.CreateClient(restarted);
        using var published = await SendAsync(restartedClient, HttpMethod.Post, "/api/v1/templates", Template("upgrade"), secret);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        await using var verify = new ServerDbContext(options);
        Assert.Equal(3, (await verify.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Equal(2, await verify.DocumentVersions.CountAsync(v => v.Kind == "recipes"));
        Assert.Equal(3, await verify.DocumentChanges.CountAsync());
        Assert.Single(await verify.Frameworks.ToListAsync());
        Assert.Single(await verify.AccessKeys.ToListAsync());
    }

    private static string Recipe(string id, string version = "1.0.0") =>
        Encoding.UTF8.GetString(RecipeLoader.Serialize(RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!
            with
        { Id = id, Version = version }));

    private static string Template(string id, string version = "1.0.0") =>
        JsonSerializer.Serialize(new SharedTemplateDefinition(1, id, version, "Modèle partagé", "asp-net-core", "1.0.0", []),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static async Task<string> WriteKeyAsync(IServiceProvider services) =>
        (await services.GetRequiredService<ServerAccessKeyStore>().CreateAsync("publication", ["write"], null)).Secret;

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string path, string? json, string? secret = null, string? etag = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        if (secret is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await client.SendAsync(request);
    }
}
