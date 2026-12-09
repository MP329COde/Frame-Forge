using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class GenerationPathGuardTests
{
    [Fact]
    public void ResolveContainedPathRejectsPathsOutsideGenerationRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"frameforge-{Guid.NewGuid():N}");

        Assert.Throws<ArgumentException>(() => GenerationPathGuard.ResolveContainedPath(root, "../outside.txt"));
        Assert.Throws<ArgumentException>(() =>
            GenerationPathGuard.ResolveContainedPath(root, Path.GetFullPath("outside.txt")));
    }

    [Fact]
    public void EnsureNoSymbolicLinksRejectsLinksInsideGenerationRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Path.Combine(Path.GetTempPath(), $"frameforge-{Guid.NewGuid():N}");
        var outside = Path.Combine(Path.GetTempPath(), $"frameforge-outside-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "linked-directory"), outside);

            Assert.Throws<IOException>(() => GenerationPathGuard.EnsureNoSymbolicLinks(root));
        }
        finally
        {
            File.Delete(Path.Combine(root, "linked-directory"));
            Directory.Delete(root, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }
}
