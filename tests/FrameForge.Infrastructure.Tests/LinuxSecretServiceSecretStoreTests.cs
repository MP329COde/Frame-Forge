using System.Security.Cryptography;
using System.Text;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LinuxSecretServiceSecretStoreTests
{
    [Fact]
    public async Task StoreUsesSecretToolAttributesAndKeepsSecretOutOfArguments()
    {
        var runner = new MemorySecretToolRunner();
        var store = new LinuxSecretServiceSecretStore(runner);
        const string secret = "secret-linux-é🔐";

        await store.SetAsync("database-password", secret);

        Assert.Equal(secret, await store.GetAsync("database-password"));
        Assert.Contains("database-password", runner.Calls.SelectMany(call => call.Arguments));
        Assert.DoesNotContain(secret, runner.Calls.SelectMany(call => call.Arguments));
        Assert.Contains(runner.Calls, call => call.Arguments[0] == "store" && call.Input is not null);
    }

    [Fact]
    public async Task DeleteIsIdempotentWhenNothingMatches()
    {
        var store = new LinuxSecretServiceSecretStore(new MemorySecretToolRunner());
        await store.SetAsync("database-password", "valeur");

        await store.DeleteAsync("database-password");
        await store.DeleteAsync("database-password");

        Assert.Null(await store.GetAsync("database-password"));
    }

    [Fact]
    public async Task DeleteWarnsWhenSecretServiceIsUnavailable()
    {
        var store = new LinuxSecretServiceSecretStore(new MemorySecretToolRunner { ReturnServiceFailure = true });

        await Assert.ThrowsAsync<SecretStoreUnavailableException>(() => store.DeleteAsync("database-password"));
    }

    [Fact]
    public async Task StoreReturnsNullOnlyForMissingSecretWithoutServiceDiagnostics()
    {
        var runner = new MemorySecretToolRunner
        {
            ReturnMissingSecret = true
        };
        var store = new LinuxSecretServiceSecretStore(runner);

        Assert.Null(await store.GetAsync("absent"));
    }

    [Fact]
    public async Task StoreWarnsInsteadOfReturningNullWhenSecretServiceIsUnavailable()
    {
        var runner = new MemorySecretToolRunner
        {
            ReturnServiceFailure = true
        };
        var store = new LinuxSecretServiceSecretStore(runner);

        var exception = await Assert.ThrowsAsync<SecretStoreUnavailableException>(
            () => store.GetAsync("database-password"));

        Assert.Contains("Avertissement", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StoreRejectsInvalidKeysBeforeStartingSecretTool()
    {
        var runner = new MemorySecretToolRunner();
        var store = new LinuxSecretServiceSecretStore(runner);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SetAsync("../secret", "value"));

        Assert.Empty(runner.Calls);
    }

    [Fact]
    public async Task DefaultStoreRejectsUnsupportedPlatforms()
    {
        if (OperatingSystem.IsLinux())
        {
            return;
        }

        var store = new LinuxSecretServiceSecretStore();

        await Assert.ThrowsAsync<PlatformNotSupportedException>(
            () => store.GetAsync("database-password"));
    }

    private sealed class MemorySecretToolRunner : ISecretToolRunner
    {
        private readonly Dictionary<string, byte[]> credentials = new(StringComparer.Ordinal);

        public List<(string[] Arguments, byte[]? Input)> Calls { get; } = [];

        public bool ReturnMissingSecret { get; init; }

        public bool ReturnServiceFailure { get; init; }

        public Task<SecretToolResult> RunAsync(
            IReadOnlyList<string> arguments,
            ReadOnlyMemory<byte>? input,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inputCopy = input?.ToArray();
            Calls.Add((arguments.ToArray(), inputCopy));
            if (ReturnServiceFailure)
            {
                return Task.FromResult(new SecretToolResult(1, [], HasStandardError: true));
            }

            var account = arguments[^1];
            switch (arguments[0])
            {
                case "store":
                    var encoded = Encoding.ASCII.GetString(inputCopy!);
                    credentials[account] = Convert.FromBase64String(encoded);
                    return Task.FromResult(new SecretToolResult(0, [], HasStandardError: false));
                case "lookup":
                    if (ReturnMissingSecret || !credentials.TryGetValue(account, out var value))
                    {
                        return Task.FromResult(new SecretToolResult(1, [], HasStandardError: false));
                    }

                    var output = Encoding.ASCII.GetBytes(Convert.ToBase64String(value) + "\n");
                    return Task.FromResult(new SecretToolResult(0, output, HasStandardError: false));
                case "clear":
                    if (!credentials.Remove(account, out var removed))
                    {
                        // Comportement réel de `secret-tool clear` sans correspondance : code 1, aucune sortie.
                        return Task.FromResult(new SecretToolResult(1, [], HasStandardError: false));
                    }

                    CryptographicOperations.ZeroMemory(removed);
                    return Task.FromResult(new SecretToolResult(0, [], HasStandardError: false));
                default:
                    throw new InvalidOperationException("Commande de test inconnue.");
            }
        }
    }
}
