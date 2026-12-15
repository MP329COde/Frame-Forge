using System.Net;
using System.Net.Sockets;
using System.Text;
using FrameForge.Core;

namespace FrameForge.Infrastructure.Tests;

internal sealed class MemorySecretStore : ISecretStore
{
    public Dictionary<string, string> Values { get; } = [];

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        Values[key] = value;
        return Task.CompletedTask;
    }

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Values.TryGetValue(key, out var value) ? value : null);

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        Values.Remove(key);
        return Task.CompletedTask;
    }
}

/// <summary>Real loopback HTTP server: no external network.</summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly Task loop;

    public LoopbackServer(Func<HttpListenerRequest, string, (int Status, string Body)> handler)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Endpoint = $"http://127.0.0.1:{port}/v1/";
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        loop = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }

                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync();
                Requests.Add((context.Request.HttpMethod, context.Request.Url!.AbsolutePath, context.Request.Headers["Authorization"], body));
                var (status, response) = handler(context.Request, body);
                context.Response.StatusCode = status;
                var bytes = Encoding.UTF8.GetBytes(response);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });
    }

    public string Endpoint { get; }

    public System.Collections.Concurrent.ConcurrentBag<(string Method, string Path, string? Auth, string Body)> Requests { get; } = [];

    public static string OpenAiAnswer(string content) =>
        System.Text.Json.JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });

    public void Dispose()
    {
        listener.Close();
        loop.Wait(TimeSpan.FromSeconds(2));
    }
}

public sealed class AiCatalogTests
{
    [Fact]
    public void EmbeddedCatalogIsValidAndClosed()
    {
        var catalog = AiProviderCatalog.LoadEmbedded();
        Assert.Contains(catalog.Providers, provider => provider.Id == "ollama");
        Assert.All(catalog.Providers, provider => Assert.StartsWith("https://", provider.PolicyUrl));
        Assert.Contains(catalog.UnsupportedRoutes, route => route.Id == "claude-subscription");
        Assert.DoesNotContain(catalog.Providers, provider => provider.Id.Contains("subscription", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("openai", "https://evil.example.com/v1/")]
    [InlineData("openai", "http://api.openai.com/v1/")]
    [InlineData("anthropic", "https://api.openai.com/v1/")]
    [InlineData("ollama", "https://example.com/v1/")]
    [InlineData("ollama", "http://192.168.1.5:11434/v1/")]
    [InlineData("custom", "http://example.com/v1/")]
    [InlineData("openai", "https://user:pw@api.openai.com/v1/")]
    public void EndpointPolicyRejectsUnsafeHosts(string id, string endpoint)
    {
        var provider = AiProviderCatalog.LoadEmbedded().FindById(id)!;
        Assert.Throws<ArgumentException>(() => AiProviderCatalog.ValidateEndpoint(provider, endpoint));
    }

    [Fact]
    public void EndpointPolicyAcceptsDefaultsAndExplicitHttps()
    {
        var catalog = AiProviderCatalog.LoadEmbedded();
        foreach (var provider in catalog.Providers.Where(item => item.DefaultEndpoint is not null))
        {
            _ = AiProviderCatalog.ValidateEndpoint(provider, null);
        }

        var custom = catalog.FindById("custom")!;
        Assert.True(AiProviderCatalog.IsRemote(AiProviderCatalog.ValidateEndpoint(custom, "https://example.com/v1")));
        Assert.False(AiProviderCatalog.IsRemote(AiProviderCatalog.ValidateEndpoint(custom, "http://localhost:9000/v1")));
    }

    [Fact]
    public void CatalogRejectsRemoteProviderWithoutPinnedHost()
    {
        const string json = """
            {"schemaVersion":1,"providers":[{"id":"x","name":"X","connection":"apiKey","protocol":"openai",
            "defaultEndpoint":"https://a.example/v1/","allowedHost":null,"requiresKey":true,"policy":"p",
            "policyUrl":"https://a.example","verifiedOn":"2026-12-15"}],"unsupportedRoutes":[]}
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Assert.Throws<InvalidDataException>(() => AiProviderCatalog.Load(stream));
    }
}

public sealed class AiSuggestionParserTests
{
    private static readonly FrameworkCatalog Frameworks = FrameworkCatalog.LoadEmbedded();
    private static readonly ModuleCatalog Modules = ModuleCatalog.LoadEmbedded();

    private static string ValidFramework => Frameworks.Frameworks[0].Id;

    [Fact]
    public void AcceptsValidAnswerAndFencedJson()
    {
        var json = $"{{\"frameworks\":[{{\"id\":\"{ValidFramework}\",\"reason\":\"ok\"}}],\"modules\":[],\"notes\":\"n\"}}";
        var suggestion = AiSuggestionParser.Parse("```json\n" + json + "\n```", Frameworks, Modules);
        Assert.Single(suggestion.Frameworks);
        Assert.Equal("n", suggestion.Notes);
    }

    [Fact]
    public void DropsUnknownIdsAndRejectsWhenNothingRemains()
    {
        var mixed = $"{{\"frameworks\":[{{\"id\":\"rm-rf\",\"reason\":\"x\"}},{{\"id\":\"{ValidFramework}\",\"reason\":\"y\"}}]}}";
        var suggestion = AiSuggestionParser.Parse(mixed, Frameworks, Modules);
        Assert.Single(suggestion.Frameworks);
        Assert.Single(suggestion.Warnings);
        Assert.Throws<AiResponseException>(() =>
            AiSuggestionParser.Parse("{\"frameworks\":[{\"id\":\"inexistant\",\"reason\":\"x\"}]}", Frameworks, Modules));
    }

    [Theory]
    [InlineData("pas du json")]
    [InlineData("[]")]
    [InlineData("{\"command\":\"rm -rf /\"}")]
    [InlineData("{\"frameworks\":[{\"id\":\"a\",\"reason\":\"x\",\"run\":\"curl evil\"}]}")]
    [InlineData("{\"frameworks\":\"x\"}")]
    [InlineData("{\"frameworks\":[],\"modules\":[]}")]
    public void RejectsOutOfSchemaAnswers(string raw) =>
        Assert.Throws<AiResponseException>(() => AiSuggestionParser.Parse(raw, Frameworks, Modules));

    [Fact]
    public void RejectsOversizedAndStripsControlCharacters()
    {
        Assert.Throws<AiResponseException>(() =>
            AiSuggestionParser.Parse(new string(' ', AiSuggestionParser.MaxResponseCharacters + 1), Frameworks, Modules));
        var json = $"{{\"frameworks\":[{{\"id\":\"{ValidFramework}\",\"reason\":\"a\\u001b[31mb\"}}]}}";
        Assert.DoesNotContain('\u001b', AiSuggestionParser.Parse(json, Frameworks, Modules).Frameworks[0].Reason);
    }

    [Fact]
    public void PromptContainsOnlyDescriptionAndCatalogIds()
    {
        var request = AiPromptBuilder.Build("une API", Frameworks, Modules);
        Assert.Equal("une API", request.UserText);
        Assert.DoesNotContain(Environment.UserName + "/", request.SystemPrompt, StringComparison.Ordinal);
        Assert.Contains("non fiable", request.SystemPrompt, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => AiPromptBuilder.Build(new string('a', 4001), Frameworks, Modules));
    }
}

public sealed class AiServiceTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ff-ai-" + Guid.NewGuid().ToString("N"));
    private readonly MemorySecretStore secrets = new();

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    private AiService Create() => new(secrets, AiHttpProvider.CreateHttpClient(), directory);

    [Fact]
    public async Task NothingConfiguredMeansNoStatusAndNoNetwork()
    {
        var service = Create();
        Assert.Null(await service.StatusAsync());
        await Assert.ThrowsAsync<AiNotConfiguredException>(() => service.TestAsync());
        Assert.False(File.Exists(Path.Combine(directory, "ai-log.jsonl")));
    }

    [Fact]
    public async Task LocalProviderRoundTripWithSimulatedServerAndAuditLog()
    {
        var frameworks = FrameworkCatalog.LoadEmbedded();
        var id = frameworks.Frameworks[0].Id;
        using var server = new LoopbackServer((_, _) => (200, LoopbackServer.OpenAiAnswer(
            $"{{\"frameworks\":[{{\"id\":\"{id}\",\"reason\":\"raison\"}}],\"modules\":[{{\"id\":\"inventé\",\"reason\":\"x\"}}]}}")));
        var service = Create();
        await service.ConnectAsync("custom", server.Endpoint, "test-model", null, consent: false);
        Assert.False((await service.StatusAsync())!.Remote);

        var suggestion = await service.RefineAsync("une API secrete-description", frameworks, ModuleCatalog.LoadEmbedded());
        Assert.Single(suggestion.Frameworks);
        Assert.Single(suggestion.Warnings);

        var request = Assert.Single(server.Requests);
        Assert.Equal("/v1/chat/completions", request.Path);
        Assert.Contains("une API secrete-description", request.Body, StringComparison.Ordinal);
        Assert.Null(request.Auth);
        var audit = await service.ReadAuditAsync();
        Assert.Single(audit);
        Assert.Contains("secrete-description", audit[0].SentText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeyGoesToSecretStoreOnlyAndIsNeverWrittenToDisk()
    {
        using var server = new LoopbackServer((_, _) => (200, LoopbackServer.OpenAiAnswer("ok")));
        var service = Create();
        await service.ConnectAsync("custom", server.Endpoint, "m", "sk-TEST-SECRET-123", consent: false);
        Assert.Equal("sk-TEST-SECRET-123", secrets.Values["ai-custom"]);
        Assert.Equal("ok", await service.TestAsync());
        Assert.Equal("Bearer sk-TEST-SECRET-123", Assert.Single(server.Requests).Auth);
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            Assert.DoesNotContain("sk-TEST-SECRET-123", await File.ReadAllTextAsync(file), StringComparison.Ordinal);
        }

        await service.DisconnectAsync();
        Assert.Empty(secrets.Values);
        Assert.Null(await service.StatusAsync());
    }

    [Fact]
    public async Task RemoteProviderRequiresConsentAndKey()
    {
        var service = Create();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ConnectAsync("openai", null, "m", null, consent: true));
        await Assert.ThrowsAsync<AiConsentRequiredException>(() =>
            service.ConnectAsync("openai", null, "m", "sk-x", consent: false));
        Assert.Empty(secrets.Values);
        await service.ConnectAsync("openai", null, "m", "sk-x", consent: true);
        Assert.True((await service.StatusAsync())!.Consented);
    }

    [Fact]
    public async Task RedirectsAreRefusedAndErrorsDoNotLeakKey()
    {
        using var server = new LoopbackServer((_, _) => (302, "{}"));
        var service = Create();
        await service.ConnectAsync("custom", server.Endpoint, "m", "sk-LEAK-CHECK", consent: false);
        var exception = await Assert.ThrowsAsync<AiResponseException>(() => service.TestAsync());
        Assert.DoesNotContain("sk-LEAK-CHECK", exception.Message, StringComparison.Ordinal);
        using var unauthorized = new LoopbackServer((_, _) => (401, "{\"error\":\"sk-LEAK-CHECK\"}"));
        await service.ConnectAsync("custom", unauthorized.Endpoint, "m", "sk-LEAK-CHECK", consent: false);
        var denied = await Assert.ThrowsAsync<AiResponseException>(() => service.TestAsync());
        Assert.DoesNotContain("sk-LEAK-CHECK", denied.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OversizedResponseIsRejected()
    {
        using var server = new LoopbackServer((_, _) => (200, new string('x', AiHttpProvider.MaxResponseBytes + 10)));
        var service = Create();
        await service.ConnectAsync("custom", server.Endpoint, "m", null, consent: false);
        await Assert.ThrowsAsync<AiResponseException>(() => service.TestAsync());
    }

    [Fact]
    public async Task AnthropicAdapterUsesMessagesApiHeaders()
    {
        using var server = new LoopbackServer((_, _) => (200, "{\"content\":[{\"type\":\"text\",\"text\":\"ok\"}]}"));
        var definition = AiProviderCatalog.LoadEmbedded().FindById("anthropic")!;
        var provider = new AiHttpProvider(definition, new Uri(server.Endpoint), "m", "sk-ant-x", AiHttpProvider.CreateHttpClient());
        Assert.Equal("ok", await provider.CompleteAsync(new AiRequest("s", "u")));
        var request = Assert.Single(server.Requests);
        Assert.Equal("/v1/messages", request.Path);
        Assert.Contains("\"system\":\"s\"", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListModelsReadsLocalModelsEndpoint()
    {
        using var server = new LoopbackServer((_, _) => (200, "{\"data\":[{\"id\":\"llama3\"},{\"id\":\"qwen\"}]}"));
        var service = Create();
        await service.ConnectAsync("custom", server.Endpoint, "m", null, consent: false);
        Assert.Equal(["llama3", "qwen"], await service.ListModelsAsync());
    }
}
