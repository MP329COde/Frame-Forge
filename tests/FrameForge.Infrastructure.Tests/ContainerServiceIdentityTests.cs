using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class ContainerServiceIdentityTests : IDisposable
{
    private readonly string root = Path.Combine(Directory.GetCurrentDirectory(), "service-profiles-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ListAndUnconfirmedOperationsDoNotCreateIdentityAndProfilesAreIsolated()
    {
        var profileA = Path.Combine(root, "a");
        var profileB = Path.Combine(root, "b");
        Directory.CreateDirectory(profileA);
        Directory.CreateDirectory(profileB);
        var storeA = new ContainerServiceIdentityStore(profileA);
        var storeB = new ContainerServiceIdentityStore(profileB);
        var runnerA = new FakeRunner();
        var runnerB = new FakeRunner();
        var a = new ContainerServiceLifecycle(runnerA, identityStore: storeA);
        var b = new ContainerServiceLifecycle(runnerB, identityStore: storeB);

        var list = await a.ListAsync();
        Assert.Contains("profil non initialisé", list.Single(s => s.Id == "mailpit").State);
        Assert.True((await a.ExecuteAsync("mailpit", "up", true, false, false)).Success);
        Assert.False((await a.ExecuteAsync("mailpit", "up", false, false, true)).Success);
        Assert.False((await a.ExecuteAsync("mailpit", "up", false, true, false)).Success);
        Assert.Null(storeA.Read());
        Assert.False(Directory.Exists(Path.Combine(profileA, "FrameForge")));

        await a.ExecuteAsync("mailpit", "up", false, true, true);
        await b.ExecuteAsync("mailpit", "up", false, true, true);
        var first = storeA.Read();
        var second = storeB.Read();
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.Equal(first, new ContainerServiceIdentityStore(profileA).Read());
        Assert.Contains(first, string.Join(" ", runnerA.Commands[^1]), StringComparison.Ordinal);
        Assert.Contains(second, string.Join(" ", runnerB.Commands[^1]), StringComparison.Ordinal);
        Assert.DoesNotContain(second, string.Join(" ", runnerA.Commands[^1]), StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidPersistedIdentityIsNotReplaced()
    {
        var profile = Path.Combine(root, "profile");
        var directory = Path.Combine(profile, "FrameForge");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "service-owner-v2");
        File.WriteAllText(path, "invalid");
        var store = new ContainerServiceIdentityStore(profile);
        Assert.Throws<InvalidOperationException>(store.Create);
        Assert.Equal("invalid", File.ReadAllText(path));
    }

    [Fact]
    public void LinkedAncestorIsRejectedBeforeCreatingMissingDirectories()
    {
        var target = Path.Combine(root, "target");
        var link = Path.Combine(root, "link");
        Directory.CreateDirectory(target);
        Directory.CreateSymbolicLink(link, target);
        var store = new ContainerServiceIdentityStore(Path.Combine(link, "missing", "profile"));

        Assert.Throws<InvalidOperationException>(store.Read);
        Assert.Throws<InvalidOperationException>(store.Create);
        Assert.Empty(Directory.EnumerateFileSystemEntries(target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LinkedIdentityIsNeverReadOrReplaced(bool targetExists)
    {
        var profile = Path.Combine(root, "profile");
        var directory = Path.Combine(profile, "FrameForge");
        var target = Path.Combine(root, "target");
        Directory.CreateDirectory(directory);
        if (targetExists)
        {
            File.WriteAllText(target, "1234567890abcdef1234567890abcdef");
        }

        File.CreateSymbolicLink(Path.Combine(directory, "service-owner-v2"), target);
        var store = new ContainerServiceIdentityStore(profile);
        Assert.Throws<InvalidOperationException>(store.Read);
        Assert.Throws<InvalidOperationException>(store.Create);
        if (targetExists)
        {
            Assert.Equal("1234567890abcdef1234567890abcdef", File.ReadAllText(target));
        }
        else
        {
            Assert.False(File.Exists(target));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            TestCleanup.DeleteDirectory(root);
        }
    }

    private sealed class FakeRunner : ILocalDiagnosticCommandRunner
    {
        public List<string[]> Commands { get; } = [];
        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Commands.Add(arguments.ToArray());
            return Task.FromResult(arguments.Contains("version")
                ? new DiagnosticCommandResult(true, 0, "29.0", "", "")
                : new DiagnosticCommandResult(false, null, "", "", "test"));
        }
    }
}
