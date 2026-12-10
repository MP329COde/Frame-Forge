using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class WindowsCredentialSecretStoreTests
{
    [Fact]
    public async Task StoreUsesNamespacedKeysAndRoundTripsUtf8Secrets()
    {
        var credentialApi = new MemoryCredentialApi();
        var store = new WindowsCredentialSecretStore(credentialApi);
        const string secret = "mot-de-passe-é🔐";

        await store.SetAsync("database-password", secret);

        Assert.Equal(secret, await store.GetAsync("database-password"));
        Assert.True(credentialApi.Contains("FrameForge/database-password"));

        await store.DeleteAsync("database-password");

        Assert.Null(await store.GetAsync("database-password"));
    }

    [Fact]
    public async Task StoreRejectsInvalidKeysBeforeCallingCredentialApi()
    {
        var credentialApi = new MemoryCredentialApi();
        var store = new WindowsCredentialSecretStore(credentialApi);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync("../secret", "value"));

        Assert.Empty(credentialApi.Targets);
    }

    [Fact]
    public async Task StoreRejectsSecretsLargerThanWindowsCredentialLimit()
    {
        var credentialApi = new MemoryCredentialApi();
        var store = new WindowsCredentialSecretStore(credentialApi);
        var oversizedSecret = string.Concat(Enumerable.Repeat("🔐", 641));

        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync("oversized", oversizedSecret));

        Assert.Empty(credentialApi.Targets);
    }

    [Fact]
    public void DefaultStoreRejectsUnsupportedPlatforms()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new WindowsCredentialSecretStore();

        Assert.Throws<PlatformNotSupportedException>(() =>
        {
            _ = store.GetAsync("database-password");
        });
    }

    private sealed class MemoryCredentialApi : IWindowsCredentialApi
    {
        private readonly Dictionary<string, byte[]> credentials = new(StringComparer.Ordinal);

        public IReadOnlyCollection<string> Targets => credentials.Keys;

        public void Write(string target, byte[] credentialBlob)
        {
            credentials[target] = credentialBlob.ToArray();
        }

        public byte[]? Read(string target)
        {
            return credentials.TryGetValue(target, out var value) ? value.ToArray() : null;
        }

        public void Delete(string target)
        {
            if (credentials.Remove(target, out var value))
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(value);
            }
        }

        public bool Contains(string target)
        {
            return credentials.ContainsKey(target);
        }
    }
}
