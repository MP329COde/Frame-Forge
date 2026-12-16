using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class ProcessCommandResolverToolProbeTests
{
    [Theory]
    [InlineData("yarn")]
    [InlineData("pnpm")]
    [InlineData("corepack")]
    [InlineData("brew")]
    [InlineData("winget")]
    [InlineData("bun")]
    [InlineData("cargo")]
    public void VersionProbeIsAllowedOnlyForTheFixedReadOnlyArgument(string tool)
    {
        Assert.Equal(tool, Path.GetFileNameWithoutExtension(ProcessCommandResolver.Resolve(tool, ["--version"]).Executable));
        Assert.Throws<ArgumentException>(() => ProcessCommandResolver.Resolve(tool, ["install", "--global", "x"]));
        Assert.Throws<ArgumentException>(() => ProcessCommandResolver.Resolve(tool, ["--version", "&calc"]));
    }

    [Fact]
    public void GoUsesItsVersionSubcommandOnly()
    {
        Assert.Equal("go", ProcessCommandResolver.Resolve("go", ["version"]).Executable);
        Assert.Throws<ArgumentException>(() => ProcessCommandResolver.Resolve("go", ["run", "x.go"]));
    }

    [Fact]
    public void WindowsShimPrefersExeThenCmdAndIgnoresRelativeDirectories()
    {
        var root = Path.Combine(Path.GetTempPath(), "ff-shim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "yarn.cmd"), "@echo off");
            Assert.Equal(Path.Combine(root, "yarn.cmd"), ProcessCommandResolver.ResolveWindowsShim("yarn", ["relatif", root]));
            File.WriteAllText(Path.Combine(root, "yarn.exe"), "x");
            Assert.Equal(Path.Combine(root, "yarn.exe"), ProcessCommandResolver.ResolveWindowsShim("yarn", [root]));
            Assert.Null(ProcessCommandResolver.ResolveWindowsShim("pnpm", [root]));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
