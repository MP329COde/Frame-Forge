using System.CommandLine;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Cli.Tests;

[Collection("ConsoleRedirect")]
public sealed class AiCommandsTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ff-cli-ai-" + Guid.NewGuid().ToString("N"));
    private readonly MemorySecrets secrets = new();

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private AiService Service() => new(secrets, AiHttpProvider.CreateHttpClient(), directory);

    private async Task<(int Exit, string Out, string Err)> RunAsync(string[] args, string stdin = "")
    {
        var originalOut = Console.Out;
        var originalErr = Console.Error;
        var originalIn = Console.In;
        using var output = new StringWriter();
        using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        Console.SetIn(new StringReader(stdin));
        try
        {
            var root = new RootCommand();
            var service = Service();
            root.Subcommands.Add(AiCommands.Create(() => service));
            var exit = await root.Parse(args).InvokeAsync();
            return (exit, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalErr);
            Console.SetIn(originalIn);
        }
    }

    [Fact]
    public async Task ProvidersListsPoliciesAndRefusedSubscriptionRoutes()
    {
        var (exit, output, _) = await RunAsync(["ai", "providers"]);
        Assert.Equal(0, exit);
        Assert.Contains("ollama", output, StringComparison.Ordinal);
        Assert.Contains("Non pris en charge", output, StringComparison.Ordinal);
        Assert.Contains("https://code.claude.com/docs/en/legal-and-compliance", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StatusWithoutConfigurationStaysOffline()
    {
        var (exit, output, _) = await RunAsync(["ai", "status"]);
        Assert.Equal(0, exit);
        Assert.Contains("hors ligne", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemoteConnectNeedsConsentAndKeyNeverEchoed()
    {
        var (exit, output, error) = await RunAsync(["ai", "connect", "openai", "--model", "m", "--stdin"], "sk-CLI-SECRET\n");
        Assert.Equal(1, exit);
        Assert.DoesNotContain("sk-CLI-SECRET", output + error, StringComparison.Ordinal);
        Assert.Empty(secrets.Values);

        (exit, output, error) = await RunAsync(["ai", "connect", "openai", "--model", "m", "--stdin", "--consent"], "sk-CLI-SECRET\n");
        Assert.Equal(0, exit);
        Assert.DoesNotContain("sk-CLI-SECRET", output + error, StringComparison.Ordinal);
        Assert.Equal("sk-CLI-SECRET", secrets.Values["ai-openai"]);

        (exit, output, _) = await RunAsync(["ai", "status", "--json"]);
        Assert.DoesNotContain("sk-CLI-SECRET", output, StringComparison.Ordinal);

        (exit, _, _) = await RunAsync(["ai", "disconnect"]);
        Assert.Equal(0, exit);
        Assert.Empty(secrets.Values);
    }

    [Fact]
    public async Task DescribeWithRemoteProviderShowsPreviewAndSendsNothingWithoutConfirmation()
    {
        var service = Service();
        await service.ConnectAsync("openai", null, "m", "sk-x", consent: true);
        var originalErr = Console.Error;
        using var error = new StringWriter();
        Console.SetError(error);
        try
        {
            var (exit, suggestion) = await AiCommands.RefineAsync(
                service, "openai", "une API", FrameworkCatalog.LoadEmbedded(), confirmSend: false, CancellationToken.None);
            Assert.Equal(2, exit);
            Assert.Null(suggestion);
            Assert.Contains("une API", error.ToString(), StringComparison.Ordinal);
            Assert.Contains("--confirm-send", error.ToString(), StringComparison.Ordinal);
            Assert.Empty(await service.ReadAuditAsync());
        }
        finally
        {
            Console.SetError(originalErr);
        }
    }

    [Fact]
    public async Task DescribeWithUnconfiguredProviderFails()
    {
        var (exit, suggestion) = await AiCommands.RefineAsync(
            Service(), "ollama", "une API", FrameworkCatalog.LoadEmbedded(), false, CancellationToken.None);
        Assert.Equal(2, exit);
        Assert.Null(suggestion);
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
            Task.FromResult(Values.TryGetValue(key, out var value) ? value : null);

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            Values.Remove(key);
            return Task.CompletedTask;
        }
    }
}
