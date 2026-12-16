using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class MacOSKeychainSecretStoreTests
{
    [Fact]
    public async Task StoreUsesAccountKeysAndRoundTripsUtf8Secrets()
    {
        var keychainApi = new MemoryKeychainApi();
        var store = new MacOSKeychainSecretStore(keychainApi);
        const string secret = "trousseau-é🔐";

        await store.SetAsync("database-password", secret);

        Assert.Equal(secret, await store.GetAsync("database-password"));
        Assert.Contains("database-password", keychainApi.Accounts);

        await store.DeleteAsync("database-password");

        Assert.Null(await store.GetAsync("database-password"));
    }

    [Fact]
    public async Task StoreRejectsInvalidKeysBeforeCallingKeychainApi()
    {
        var keychainApi = new MemoryKeychainApi();
        var store = new MacOSKeychainSecretStore(keychainApi);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync("../secret", "value"));

        Assert.Empty(keychainApi.Accounts);
    }

    [Fact]
    public void DefaultStoreRejectsUnsupportedPlatforms()
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        var store = new MacOSKeychainSecretStore();

        Assert.Throws<PlatformNotSupportedException>(() =>
        {
            _ = store.GetAsync("database-password");
        });
    }

    private sealed class MemoryKeychainApi : IMacOSKeychainApi
    {
        private readonly Dictionary<string, byte[]> credentials = new(StringComparer.Ordinal);

        public IReadOnlyCollection<string> Accounts => credentials.Keys;

        public void Write(string account, byte[] secretBytes)
        {
            if (credentials.Remove(account, out var previousValue))
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(previousValue);
            }

            credentials[account] = secretBytes.ToArray();
        }

        public byte[]? Read(string account)
        {
            return credentials.TryGetValue(account, out var value) ? value.ToArray() : null;
        }

        public void Delete(string account)
        {
            if (credentials.Remove(account, out var value))
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(value);
            }
        }
    }
}
