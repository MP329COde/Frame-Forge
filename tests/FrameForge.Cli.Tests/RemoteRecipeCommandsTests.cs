using System.Text;
using System.Text.Json;
using FrameForge.Cli;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Cli.Tests;

public sealed class RemoteRecipeCommandsTests
{
    [Fact]
    public async Task FactoryRunsPlanImportAndRealPinnedGenerationWithExplicitExpectedFingerprints()
    {
        using var fixture = new Fixture();
        var commands = RemoteRecipeCommands.Create(fixture.Service, _ => false);
        string[] selection = ["remote-cli", "--version", "1.0.0", "--name", "Demo", "--output", fixture.Root];
        Assert.Equal(0, await commands.Parse(["plan", .. selection]).InvokeAsync());
        Assert.False(Directory.Exists(fixture.Recipes));
        Assert.Equal(2, await commands.Parse(["import", .. selection, "--yes"]).InvokeAsync());
        Assert.Equal(2, await commands.Parse(["import", .. selection, "--yes", "--expect-sha256", new string('0', 64)]).InvokeAsync());
        var import = await fixture.Service.PlanImportAsync("remote-cli", "1.0.0", "Demo", fixture.Root);
        Assert.Equal(0, await commands.Parse(["import", .. selection, "--yes", "--expect-sha256", import.ConfirmationSha256]).InvokeAsync());
        string[] generation = ["generate", import.Pin, "--name", "Demo", "--output", fixture.Root];
        Assert.Equal(0, await commands.Parse([.. generation, "--dry-run"]).InvokeAsync());
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Demo")));
        var plan = await fixture.Service.PlanGenerationAsync(import.Pin, "Demo", fixture.Root);
        Assert.Equal(0, await commands.Parse([.. generation, "--yes", "--expect-sha256", plan.ConfirmationSha256]).InvokeAsync());
        Assert.Equal("Projet Demo", await File.ReadAllTextAsync(Path.Combine(fixture.Root, "Demo", "README.md")));
    }

    [Fact]
    public async Task CacheChangeInsideInteractiveConfirmationCannotImportTheNewSource()
    {
        using var fixture = new Fixture();
        var confirmations = 0;
        var commands = RemoteRecipeCommands.Create(fixture.Service, _ =>
        {
            confirmations++;
            File.AppendAllText(fixture.Cache, " ");
            return true;
        });
        Assert.Equal(2, await commands.Parse(["import", "remote-cli", "--version", "1.0.0",
            "--name", "Demo", "--output", fixture.Root]).InvokeAsync());
        Assert.Equal(1, confirmations);
        Assert.False(Directory.Exists(fixture.Recipes));
    }

    [Fact]
    public async Task RefusalIsPureAndArbitraryUrlsAreNeverImportSources()
    {
        using var fixture = new Fixture();
        var commands = RemoteRecipeCommands.Create(fixture.Service, _ => false);
        Assert.Equal(2, await commands.Parse(["import", "remote-cli", "--version", "1.0.0",
            "--name", "Demo", "--output", fixture.Root]).InvokeAsync());
        Assert.Equal(2, await commands.Parse(["import", "https://evil.invalid/recipe.json", "--version", "1.0.0",
            "--name", "Demo", "--output", fixture.Root, "--yes", "--expect-sha256", new string('0', 64)]).InvokeAsync());
        Assert.False(Directory.Exists(fixture.Recipes));
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Directory.GetCurrentDirectory(), ".remote-cli-" + Guid.NewGuid().ToString("N"));
        public string Recipes => Path.Combine(Root, "recipes");
        public string Cache => Path.Combine(Root, "instance.json");
        public RemoteRecipeService Service { get; }
        private readonly NeverHttp handler = new();
        private readonly NeverSecrets secrets = new();
        private readonly HttpClient http;

        public Fixture()
        {
            http = new HttpClient(handler);
            Directory.CreateDirectory(Root);
            var recipe = new RecipeDefinition(1, "remote-cli", "1.0.0", "remote-cli", "Recette CLI",
                FrameworkSupportLevel.Experimental, [], [new RecipeVariable("projectName", "Nom", true, false)],
                [], new DeclarativeFilesGenerator(), [], [new CreateFileRecipeStep("README.md", "Projet {{projectName}}")]);
            using var document = JsonDocument.Parse(RecipeLoader.Serialize(recipe));
            File.WriteAllText(Cache, JsonSerializer.Serialize(new InstanceState(
                "https://example.invalid/", "instance-" + new string('a', 32), 1,
                [new InstanceDocument("recipes", recipe.Id, recipe.Version, 1, document.RootElement.Clone())]),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            var sdk = Path.Combine(Root, "global.json");
            File.WriteAllText(sdk, """{"sdk":{"version":"10.0.100"}}""", Encoding.UTF8);
            Service = new RemoteRecipeService(new InstanceClient(secrets, http, Cache),
                new LocalFrameworkRecipeStore(Recipes), sdk);
        }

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
            throw new InvalidOperationException("HTTP interdit.");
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
}
