using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalSessionStartupTests
{
    [UnixOnlyTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void StartupCreatesAndRemovesOnlyItsOwnConfiguration(bool macOS)
    {
        var directory = CreateDirectory();
        try
        {
            var path = Path.Combine(directory, "startup", "entry");
            var executable = Path.Combine(directory, "une application", "FrameForge.Desktop");
            var startup = new LocalSessionStartup(path, executable, macOS);
            Assert.False(startup.IsEnabled());
            startup.SetEnabled(true);
            Assert.True(startup.IsEnabled());
            Assert.Contains(executable, File.ReadAllText(path));
            startup.SetEnabled(true);
            startup.SetEnabled(false);
            Assert.False(File.Exists(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [UnixOnlyFact]
    public void ForeignConfigurationAndLinksAreNeverOverwrittenOrRemoved()
    {
        var directory = CreateDirectory();
        try
        {
            var path = Path.Combine(directory, "entry");
            var startup = new LocalSessionStartup(path, Path.Combine(directory, "FrameForge.Desktop"), false);
            File.WriteAllText(path, "étranger");
            Assert.Throws<IOException>(() => startup.IsEnabled());
            Assert.Throws<IOException>(() => startup.SetEnabled(true));
            Assert.Throws<IOException>(() => startup.SetEnabled(false));
            Assert.Equal("étranger", File.ReadAllText(path));
            File.Delete(path);
            File.CreateSymbolicLink(path, Path.Combine(directory, "missing"));
            Assert.Throws<IOException>(() => startup.SetEnabled(true));
            Assert.False(File.Exists(Path.Combine(directory, "missing")));
            File.Delete(path);
            var actualDirectory = Path.Combine(directory, "real");
            Directory.CreateDirectory(actualDirectory);
            var linkedDirectory = Path.Combine(directory, "linked");
            Directory.CreateSymbolicLink(linkedDirectory, actualDirectory);
            var linkedStartup = new LocalSessionStartup(
                Path.Combine(linkedDirectory, "entry"), Path.Combine(directory, "FrameForge.Desktop"), false);
            Assert.Throws<IOException>(() => linkedStartup.SetEnabled(true));
            Assert.Empty(Directory.EnumerateFiles(actualDirectory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void UnsafeOrNonNativeExecutableIsUnsupported()
    {
        var directory = CreateDirectory();
        try
        {
            Assert.False(new LocalSessionStartup(Path.Combine(directory, "entry"), "/usr/bin/dotnet", false).IsSupported);
            Assert.False(new LocalSessionStartup(Path.Combine(directory, "entry"),
                Path.Combine(directory, "$HOME", "FrameForge.Desktop"), false).IsSupported);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void WindowsStartupUsesQuotedExecutableAndOnlyDeletesItsOwnEntry()
    {
        var executable = Path.Combine(Directory.GetCurrentDirectory(), "avec espaces", "FrameForge.Desktop.exe");
        var registry = new FakeWindowsRegistry();
        var startup = new LocalSessionStartup(executable, registry);
        Assert.True(startup.IsSupported);
        Assert.False(startup.IsEnabled());
        Assert.Equal(0, registry.Commits);
        startup.SetEnabled(false);
        Assert.Equal(0, registry.Commits);
        startup.SetEnabled(true);
        Assert.Equal($"\"{executable}\"", registry.Entry.Value);
        Assert.True(startup.IsEnabled());
        startup.SetEnabled(true);
        Assert.Equal(1, registry.Commits);
        startup.SetEnabled(false);
        Assert.False(startup.IsEnabled());
        Assert.Equal(2, registry.Commits);
    }

    [Theory]
    [InlineData(true, "\"C:\\Autre\\FrameForge.Desktop.exe\"")]
    [InlineData(false, null)]
    public void WindowsStartupRefusesForeignValueOrType(bool isString, string? value)
    {
        var registry = new FakeWindowsRegistry { Entry = new(true, isString, value) };
        var startup = new LocalSessionStartup(
            Path.Combine(Directory.GetCurrentDirectory(), "FrameForge.Desktop.exe"), registry);
        Assert.Throws<IOException>(() => startup.IsEnabled());
        Assert.Throws<IOException>(() => startup.SetEnabled(true));
        Assert.Throws<IOException>(() => startup.SetEnabled(false));
        Assert.Equal(new WindowsStartupEntry(true, isString, value), registry.Entry);
        Assert.Equal(0, registry.Commits);
    }

    [Fact]
    public void WindowsStartupRejectsInvalidExecutableAndDoesNotAccessRegistry()
    {
        var registry = new FakeWindowsRegistry();
        var startup = new LocalSessionStartup(
            Path.Combine(Directory.GetCurrentDirectory(), "dotnet.exe"), registry);
        Assert.False(startup.IsSupported);
        Assert.Throws<NotSupportedException>(() => startup.SetEnabled(true));
        Assert.False(new LocalSessionStartup(
            Path.Combine(Directory.GetCurrentDirectory(), "%TEST%", "FrameForge.Desktop.exe"), registry).IsSupported);
        Assert.False(new LocalSessionStartup(
            Path.Combine(Directory.GetCurrentDirectory(), new string('a', 250), "FrameForge.Desktop.exe"), registry).IsSupported);
        Assert.Equal(0, registry.Opens);
    }

    [Fact]
    public void WindowsStartupDoesNotReplaceAnEntryWhenCommitConflicts()
    {
        var foreign = new WindowsStartupEntry(true, true, "entrée concurrente");
        var registry = new FakeWindowsRegistry { ConflictingEntry = foreign };
        var startup = new LocalSessionStartup(
            Path.Combine(Directory.GetCurrentDirectory(), "FrameForge.Desktop.exe"), registry);
        Assert.Throws<IOException>(() => startup.SetEnabled(true));
        Assert.Equal(foreign, registry.Entry);
        Assert.Equal(0, registry.Commits);
    }

    private sealed class FakeWindowsRegistry : IWindowsStartupRegistry
    {
        public WindowsStartupEntry Entry { get; set; }
        public int Opens { get; private set; }
        public int Commits { get; private set; }
        public WindowsStartupEntry? ConflictingEntry { get; init; }

        public IWindowsStartupTransaction Open(bool create)
        {
            Opens++;
            return new Transaction(this);
        }

        private sealed class Transaction(FakeWindowsRegistry registry) : IWindowsStartupTransaction
        {
            private WindowsStartupEntry entry = registry.Entry;
            public WindowsStartupEntry Read() => entry;
            public void Write(string value) => entry = new(true, true, value);
            public void Delete() => entry = default;
            public void Commit()
            {
                if (registry.ConflictingEntry is { } foreign)
                {
                    registry.Entry = foreign;
                    throw new IOException("Conflit de transaction.");
                }
                registry.Entry = entry;
                registry.Commits++;
            }
            public void Dispose() { }
        }
    }

    private static string CreateDirectory()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"startup-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }
}
