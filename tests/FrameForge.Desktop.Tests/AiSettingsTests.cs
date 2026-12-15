using System.Net;
using System.Net.Sockets;
using System.Text;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class AiSettingsTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ff-desktop-ai-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class Secrets : ISecretStore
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

    private static HttpListener StartServer(out string endpoint, Func<string> answer)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        endpoint = $"http://127.0.0.1:{port}/v1/";
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                try
                {
                    var context = await listener.GetContextAsync();
                    var bytes = Encoding.UTF8.GetBytes(answer());
                    await context.Response.OutputStream.WriteAsync(bytes);
                    context.Response.Close();
                }
                catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }
            }
        });
        return listener;
    }

    [Fact]
    public async Task AiIsOffAndDescriptionButtonHiddenByDefault()
    {
        var service = new AiService(new Secrets(), AiHttpProvider.CreateHttpClient(), directory);
        var shell = new MainWindowViewModel(null, null, new StubGenerator());
        var settings = new SettingsScreenViewModel(shell, aiService: service);
        await settings.Ai.RefreshAsync();
        Assert.False(settings.Ai.IsConfigured);
        Assert.Contains("hors ligne", settings.Ai.Status, StringComparison.Ordinal);
        Assert.False(shell.DescriptionScreen.CanRefineWithAi);
        Assert.Equal(3, settings.Ai.UnsupportedRoutes.Count);
        Assert.All(settings.Ai.Providers, provider => Assert.Contains("vérifié le", provider.PolicyLine, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConnectClearsKeyAndRemoteNeedsConsent()
    {
        var secrets = new Secrets();
        var ai = new AiSettingsViewModel(new AiService(secrets, AiHttpProvider.CreateHttpClient(), directory));
        ai.SelectedProvider = ai.Providers.First(provider => provider.Definition.Id == "openai");
        ai.Model = "m";
        ai.ApiKey = "sk-VM-SECRET";
        await ai.ConnectCommand.ExecuteAsync(null);
        Assert.Empty(ai.ApiKey);
        Assert.Empty(secrets.Values);
        Assert.Contains("consentement", ai.Status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sk-VM-SECRET", ai.Status, StringComparison.Ordinal);

        ai.ApiKey = "sk-VM-SECRET";
        ai.Consent = true;
        await ai.ConnectCommand.ExecuteAsync(null);
        Assert.True(ai.IsConfigured);
        Assert.True(ai.ConfiguredRemote);
        Assert.Equal("sk-VM-SECRET", secrets.Values["ai-openai"]);
        await ai.DisconnectCommand.ExecuteAsync(null);
        Assert.False(ai.IsConfigured);
        Assert.Empty(secrets.Values);
    }

    [Fact]
    public async Task LocalRefineFromDescriptionScreenShowsValidatedSuggestions()
    {
        var frameworks = FrameworkCatalog.LoadEmbedded();
        var frameworkId = frameworks.Frameworks[0].Id;
        var body = System.Text.Json.JsonSerializer.Serialize(new
        {
            choices = new[]
            {
                new { message = new { content = $"{{\"frameworks\":[{{\"id\":\"{frameworkId}\",\"reason\":\"adapte\"}},{{\"id\":\"invente\",\"reason\":\"x\"}}]}}" } }
            }
        });
        using var server = StartServer(out var endpoint, () => body);
        var service = new AiService(new Secrets(), AiHttpProvider.CreateHttpClient(), directory);
        await service.ConnectAsync("custom", endpoint, "m", null, consent: false);
        var shell = new MainWindowViewModel(frameworks, null, new StubGenerator(), aiService: service);
        await shell.SettingsScreen.Ai.RefreshAsync();
        var description = shell.DescriptionScreen;
        description.ProjectDescription = "une API";
        Assert.True(description.CanRefineWithAi);

        await description.RefineWithAiCommand.ExecuteAsync(null);
        Assert.False(description.IsAiConfirmationPending);
        Assert.Single(description.AiSuggestionLines);
        Assert.Contains("absent du catalogue", description.AiMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemoteRefineRequiresPreviewConfirmationBeforeSending()
    {
        var frameworks = FrameworkCatalog.LoadEmbedded();
        var service = new AiService(new Secrets(), AiHttpProvider.CreateHttpClient(), directory);
        await service.ConnectAsync("openai", null, "m", "sk-x", consent: true);
        var shell = new MainWindowViewModel(frameworks, null, new StubGenerator(), aiService: service);
        await shell.SettingsScreen.Ai.RefreshAsync();
        shell.DescriptionScreen.ProjectDescription = "une API texte-exact";
        await shell.DescriptionScreen.RefineWithAiCommand.ExecuteAsync(null);
        Assert.True(shell.DescriptionScreen.IsAiConfirmationPending);
        Assert.Contains("texte-exact", shell.DescriptionScreen.AiPreview, StringComparison.Ordinal);
        Assert.Empty(await service.ReadAuditAsync());
        shell.DescriptionScreen.CancelAiConfirmationCommand.Execute(null);
        Assert.False(shell.DescriptionScreen.IsAiConfirmationPending);
        Assert.Empty(await service.ReadAuditAsync());
    }

    private sealed class StubGenerator : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(ProjectGenerationPlan plan, bool allowNetwork, CancellationToken cancellationToken, IProgress<ProjectGenerationOutput>? progress = null) => throw new NotSupportedException();
    }
}
