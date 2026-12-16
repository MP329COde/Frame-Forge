namespace FrameForge.Infrastructure.Tests;

public sealed class FrameForgePathsTests
{
    [Fact]
    public void ConfiguredAbsolutePathIsUsed()
    {
        var path = Path.Combine(Path.GetTempPath(), "ff-paths-test");
        Assert.Equal(Path.GetFullPath(path), FrameForgePaths.Resolve(path + Path.DirectorySeparatorChar));
    }

    [Theory]
    [InlineData("relative/dir")]
    [InlineData("/")]
    public void InvalidConfiguredPathIsRejected(string value) =>
        Assert.Throws<InvalidOperationException>(() => FrameForgePaths.Resolve(value));

    [Fact]
    public void UnsetVariableFallsBackToUserDataFolder()
    {
        var expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameForge");
        Assert.Equal(expected, FrameForgePaths.Resolve(null));
        Assert.Equal(expected, FrameForgePaths.Resolve("  "));
    }

    [Fact]
    public void TestAssemblyIsIsolatedFromRealUserData()
    {
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameForge");
        Assert.NotEqual(real, FrameForgePaths.DataDirectory);
        Assert.Equal(FrameForgePaths.DataDirectory, Path.GetDirectoryName(FrameForgePaths.Combine("history.db")));
    }
}
