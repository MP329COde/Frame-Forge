using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

/// <summary>
/// Test aller-retour sur le coffre natif réel. Il n'est exécuté que lorsque FRAMEFORGE_NATIVE_SECRET_TESTS=1
/// (VM de CI jetable) : il ne doit jamais s'exécuter sur le trousseau personnel d'un poste.
/// </summary>
public sealed class NativeSecretFactAttribute : FactAttribute
{
    public NativeSecretFactAttribute(string platform)
    {
        var enabled = Environment.GetEnvironmentVariable("FRAMEFORGE_NATIVE_SECRET_TESTS") == "1";
        var matches = platform switch
        {
            "windows" => OperatingSystem.IsWindows(),
            "macos" => OperatingSystem.IsMacOS(),
            "linux" => OperatingSystem.IsLinux(),
            _ => false
        };
        if (!enabled || !matches)
        {
            Skip = "Coffre natif ignoré : réservé à une VM de CI (FRAMEFORGE_NATIVE_SECRET_TESTS=1) sur " + platform + ".";
        }
    }
}

public sealed class NativeSecretStoreTests
{
    [NativeSecretFact("windows")]
    public Task WindowsCredentialManagerRoundTrips() => RoundTripAsync(new WindowsCredentialSecretStore());

    [NativeSecretFact("macos")]
    public Task MacOsKeychainRoundTrips() => RoundTripAsync(new MacOSKeychainSecretStore());

    [NativeSecretFact("linux")]
    public Task LinuxSecretServiceRoundTrips() => RoundTripAsync(new LinuxSecretServiceSecretStore());

    private static async Task RoundTripAsync(ISecretStore store)
    {
        var key = "ci-native-" + Guid.NewGuid().ToString("N");
        const string first = "Sécret-é✓-1";
        const string second = "second-valeur";
        try
        {
            Assert.Null(await store.GetAsync(key));
            await store.SetAsync(key, first);
            Assert.Equal(first, await store.GetAsync(key));
            await store.SetAsync(key, second);
            Assert.Equal(second, await store.GetAsync(key));
            await store.DeleteAsync(key);
            Assert.Null(await store.GetAsync(key));
            await store.DeleteAsync(key);
        }
        finally
        {
            await store.DeleteAsync(key);
        }
    }
}
