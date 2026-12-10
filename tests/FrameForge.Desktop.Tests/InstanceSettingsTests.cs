using System.Net;
using System.Text;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class InstanceSettingsTests
{
    [Fact]
    public async Task SettingsAuthenticateClearSecretAndDisconnect()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"instance-settings-{Guid.NewGuid():N}");
        try
        {
            var secrets = new MemorySecrets();
            var client = new InstanceClient(secrets, new HttpClient(new Handler()), Path.Combine(directory, "instance.json"));
            var shell = new MainWindowViewModel(null, null, new StubGenerator());
            var settings = new SettingsScreenViewModel(shell, instanceClient: client)
            {
                InstanceUrl = "https://example.com",
                InstanceKey = "test-key"
            };
            await settings.ConnectInstanceCommand.ExecuteAsync(null);
            Assert.Empty(settings.InstanceKey);
            Assert.Contains("authentifiée", settings.InstanceStatus);
            await settings.TestInstanceCommand.ExecuteAsync(null);
            Assert.Contains("authentifiée", settings.InstanceStatus);
            await settings.LogoutInstanceCommand.ExecuteAsync(null);
            Assert.Null(secrets.Value);
            Assert.Contains("déconnectée", settings.InstanceStatus);
        }
        finally { if (Directory.Exists(directory)) TestCleanup.DeleteDirectory(directory); }
    }

    [Fact]
    public async Task CancelSyncStopsRequestAndKeepsCommittedPagesForResume()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"instance-settings-{Guid.NewGuid():N}");
        try
        {
            var handler = new PagedHandler();
            var client = new InstanceClient(new MemorySecrets(), new HttpClient(handler), Path.Combine(directory, "instance.json"));
            var settings = new SettingsScreenViewModel(new MainWindowViewModel(null, null, new StubGenerator()), instanceClient: client)
            {
                InstanceUrl = "https://example.com",
                InstanceKey = "test-key"
            };
            await settings.ConnectInstanceCommand.ExecuteAsync(null);
            var running = settings.SyncInstanceCommand.ExecuteAsync(null);
            await handler.SecondPageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAsync<IOException>(() => client.StatusAsync());
            Assert.True(settings.IsInstanceBusy);
            Assert.False(settings.ConnectInstanceCommand.CanExecute(null));
            Assert.False(settings.TestInstanceCommand.CanExecute(null));
            Assert.False(settings.SyncInstanceCommand.CanExecute(null));
            Assert.False(settings.LogoutInstanceCommand.CanExecute(null));
            settings.InstanceKey = "à conserver";
            await settings.ConnectInstanceCommand.ExecuteAsync(null);
            await settings.TestInstanceCommand.ExecuteAsync(null);
            await settings.LogoutInstanceCommand.ExecuteAsync(null);
            Assert.Equal("à conserver", settings.InstanceKey);
            Assert.Equal("Synchronisation en cours…", settings.InstanceStatus);
            Assert.True(settings.SyncInstanceCancelCommand.CanExecute(null));
            settings.SyncInstanceCancelCommand.Execute(null);
            await running.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(handler.CancellationObserved);
            Assert.False(settings.IsInstanceBusy);
            Assert.True(settings.ConnectInstanceCommand.CanExecute(null));
            Assert.True(settings.TestInstanceCommand.CanExecute(null));
            Assert.True(settings.SyncInstanceCommand.CanExecute(null));
            Assert.True(settings.LogoutInstanceCommand.CanExecute(null));
            Assert.Contains("annulée", settings.InstanceStatus);
            var saved = await client.StatusAsync();
            Assert.Equal(1, saved!.Cursor);
            Assert.Equal(1, saved.Documents);
            handler.Resume = true;
            await settings.SyncInstanceCommand.ExecuteAsync(null);
            Assert.Equal(2, (await client.StatusAsync())!.Cursor);
            Assert.Contains("terminée", settings.InstanceStatus);
        }
        finally { if (Directory.Exists(directory)) TestCleanup.DeleteDirectory(directory); }
    }

    [Fact]
    public async Task ReconnectReportsOldSecretCleanupFailureWithoutExposingError()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"instance-settings-{Guid.NewGuid():N}");
        try
        {
            var secrets = new MemorySecrets();
            var client = new InstanceClient(secrets, new HttpClient(new Handler()), Path.Combine(directory, "instance.json"));
            var settings = new SettingsScreenViewModel(new MainWindowViewModel(null, null, new StubGenerator()), instanceClient: client)
            {
                InstanceUrl = "https://example.com",
                InstanceKey = "test-key"
            };
            await settings.ConnectInstanceCommand.ExecuteAsync(null);
            secrets.FailDelete = true;
            settings.InstanceKey = "test-key";
            await settings.ConnectInstanceCommand.ExecuteAsync(null);
            Assert.Contains("Connexion authentifiée enregistrée", settings.InstanceStatus);
            Assert.Contains("ancienne clé", settings.InstanceStatus);
            Assert.DoesNotContain("détail confidentiel", settings.InstanceStatus);
            Assert.Equal(2, secrets.Values.Count);
            Assert.NotNull(await client.StatusAsync(true));
        }
        finally { if (Directory.Exists(directory)) TestCleanup.DeleteDirectory(directory); }
    }

    [Fact]
    public async Task ConnectTestAndLogoutAlsoDisableAllInstanceOperations()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"instance-settings-{Guid.NewGuid():N}");
        var handler = new BlockingHandler();
        var secrets = new MemorySecrets();
        try
        {
            var client = new InstanceClient(secrets, new HttpClient(handler), Path.Combine(directory, "instance.json"));
            var settings = new SettingsScreenViewModel(new MainWindowViewModel(null, null, new StubGenerator()), instanceClient: client)
            {
                InstanceUrl = "https://example.com",
                InstanceKey = "test-key"
            };
            handler.Block();
            var connecting = settings.ConnectInstanceCommand.ExecuteAsync(null);
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            AssertInstanceCommandsDisabled(settings);
            handler.Release();
            await connecting.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(settings.IsInstanceBusy);
            handler.Block();
            var testing = settings.TestInstanceCommand.ExecuteAsync(null);
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            AssertInstanceCommandsDisabled(settings);
            handler.Release();
            await testing.WaitAsync(TimeSpan.FromSeconds(5));
            secrets.DeleteGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var loggingOut = settings.LogoutInstanceCommand.ExecuteAsync(null);
            await secrets.DeleteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            AssertInstanceCommandsDisabled(settings);
            secrets.DeleteGate.SetResult();
            await loggingOut.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(settings.IsInstanceBusy);
            Assert.True(settings.ConnectInstanceCommand.CanExecute(null));
        }
        finally
        {
            handler.Release();
            secrets.DeleteGate?.TrySetResult();
            if (Directory.Exists(directory)) TestCleanup.DeleteDirectory(directory);
        }
    }

    private static void AssertInstanceCommandsDisabled(SettingsScreenViewModel settings)
    {
        Assert.True(settings.IsInstanceBusy);
        Assert.False(settings.ConnectInstanceCommand.CanExecute(null));
        Assert.False(settings.TestInstanceCommand.CanExecute(null));
        Assert.False(settings.SyncInstanceCommand.CanExecute(null));
        Assert.False(settings.LogoutInstanceCommand.CanExecute(null));
    }

    private sealed class BlockingHandler : HttpMessageHandler
    {
        private TaskCompletionSource? gate;
        public TaskCompletionSource Started { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Block()
        {
            Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        public void Release() => gate?.TrySetResult();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers.Authorization?.Parameter != "test-key") return new(HttpStatusCode.Unauthorized);
            if (gate is not null)
            {
                Started.TrySetResult();
                await gate.Task.WaitAsync(cancellationToken);
            }
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}", Encoding.UTF8, "application/json") };
        }
    }

    private sealed class PagedHandler : HttpMessageHandler
    {
        public TaskCompletionSource SecondPageStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool CancellationObserved { get; private set; }
        public bool Resume { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers.Authorization?.Parameter != "test-key")
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            var query = request.RequestUri!.Query;
            if (query.EndsWith("limit=1", StringComparison.Ordinal))
                return Json("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}");
            if (query.Contains("after=0", StringComparison.Ordinal))
                return Json("{\"nextCursor\":1,\"upperBound\":2,\"hasMore\":true,\"changes\":[{\"sequence\":1,\"kind\":\"recipes\",\"id\":\"one\",\"version\":\"1.0.0\",\"revision\":1,\"deleted\":false,\"document\":{}}]}");
            if (!Resume)
            {
                SecondPageStarted.TrySetResult();
                try { await Task.Delay(Timeout.Infinite, cancellationToken); }
                catch (OperationCanceledException) { CancellationObserved = true; throw; }
            }
            return Json("{\"nextCursor\":2,\"upperBound\":2,\"hasMore\":false,\"changes\":[{\"sequence\":2,\"kind\":\"recipes\",\"id\":\"one\",\"version\":\"1.0.0\",\"revision\":2,\"deleted\":true,\"document\":null}]}");
        }

        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = request.Headers.Authorization?.Parameter == "test-key"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"nextCursor\":0,\"upperBound\":0,\"hasMore\":false,\"changes\":[]}", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return Task.FromResult(response);
        }
    }
    private sealed class MemorySecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];
        public string? Value => Values.Values.FirstOrDefault();
        public bool FailDelete { get; set; }
        public TaskCompletionSource? DeleteGate { get; set; }
        public TaskCompletionSource DeleteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) { Values[key] = value; return Task.CompletedTask; }
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(Values.GetValueOrDefault(key));
        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            if (FailDelete) throw new IOException("détail confidentiel");
            if (DeleteGate is not null)
            {
                DeleteStarted.TrySetResult();
                await DeleteGate.Task.WaitAsync(cancellationToken);
            }
            Values.Remove(key);
        }
    }
    private sealed class StubGenerator : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(ProjectGenerationPlan plan, bool allowNetwork, CancellationToken cancellationToken, IProgress<ProjectGenerationOutput>? progress = null) => throw new NotSupportedException();
    }
}
