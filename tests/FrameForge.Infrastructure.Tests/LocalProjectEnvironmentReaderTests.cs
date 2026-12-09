using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalProjectEnvironmentReaderTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"env-test-{Guid.NewGuid():N}");

    public LocalProjectEnvironmentReaderTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void ReadsOnlyKeysWithoutExpandingOrApplyingValues()
    {
        var key = $"FRAMEFORGE_TEST_{Guid.NewGuid():N}";
        File.WriteAllText(Path.Combine(directory, ".env"),
            $"# comment\nexport {key}=\"secret $HOME\" # note\nEMPTY=\nTOKEN='another secret'\n");

        var result = LocalProjectEnvironmentReader.Read(directory);

        Assert.Equal(ProjectEnvironmentStatus.Success, result.Status);
        Assert.Equal([key, "EMPTY", "TOKEN"], result.Keys);
        Assert.Null(Environment.GetEnvironmentVariable(key));
    }

    [Fact]
    public void ReportsMissingAndRejectsInvalidPaths()
    {
        Assert.Equal(ProjectEnvironmentStatus.Missing, LocalProjectEnvironmentReader.Read(directory).Status);
        Assert.Equal(ProjectEnvironmentStatus.Unavailable, LocalProjectEnvironmentReader.Read("relative").Status);
        Assert.Equal(ProjectEnvironmentStatus.Unavailable, LocalProjectEnvironmentReader.Read(Path.Combine(directory, "absent")).Status);
        Directory.CreateDirectory(Path.Combine(directory, ".env"));
        Assert.Equal(ProjectEnvironmentStatus.Unavailable, LocalProjectEnvironmentReader.Read(directory).Status);
    }

    [Theory]
    [InlineData("GOOD=secret\nnot a key=leaked")]
    [InlineData("GOOD=secret\nBAD=\"unclosed")]
    [InlineData("GOOD=secret\nGOOD=duplicate")]
    public void MalformedFileReturnsNoPartialData(string content)
    {
        File.WriteAllText(Path.Combine(directory, ".env"), content);
        var result = LocalProjectEnvironmentReader.Read(directory);
        Assert.Equal(ProjectEnvironmentStatus.Invalid, result.Status);
        Assert.Empty(result.Keys);
    }

    [Fact]
    public void RejectsOversizedFilesTooManyLinesAndInvalidUtf8()
    {
        var path = Path.Combine(directory, ".env");
        File.WriteAllText(path, $"KEY={new string('x', 65_536)}");
        Assert.Equal(ProjectEnvironmentStatus.Invalid, LocalProjectEnvironmentReader.Read(directory).Status);
        File.WriteAllText(path, string.Join('\n', Enumerable.Repeat("#", 1_001)));
        Assert.Equal(ProjectEnvironmentStatus.Invalid, LocalProjectEnvironmentReader.Read(directory).Status);
        File.WriteAllBytes(path, [0xff]);
        Assert.Equal(ProjectEnvironmentStatus.Invalid, LocalProjectEnvironmentReader.Read(directory).Status);
    }

    [Fact]
    public void ReportsUnreadableFileWithoutExposingContent()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var path = Path.Combine(directory, ".env");
        File.WriteAllText(path, "TOKEN=private-value");
        var originalMode = File.GetUnixFileMode(path);
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.None);
            var result = LocalProjectEnvironmentReader.Read(directory);
            Assert.Equal(ProjectEnvironmentStatus.Unavailable, result.Status);
            Assert.Empty(result.Keys);
        }
        finally
        {
            File.SetUnixFileMode(path, originalMode);
        }
    }

    [Fact]
    public void RejectsSymbolicLinksForFileProjectAndAncestor()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var project = Path.Combine(directory, "project");
        Directory.CreateDirectory(project);
        var target = Path.Combine(directory, "target");
        File.WriteAllText(target, "SECRET=value");
        File.CreateSymbolicLink(Path.Combine(project, ".env"), target);
        Assert.Equal(ProjectEnvironmentStatus.Unavailable, LocalProjectEnvironmentReader.Read(project).Status);
        File.Delete(Path.Combine(project, ".env"));
        File.WriteAllText(Path.Combine(project, ".env"), "SECRET=value");
        var link = Path.Combine(directory, "link");
        Directory.CreateSymbolicLink(link, project);
        Assert.Equal(ProjectEnvironmentStatus.Unavailable, LocalProjectEnvironmentReader.Read(link).Status);
        var child = Path.Combine(project, "child");
        Directory.CreateDirectory(child);
        Assert.Equal(ProjectEnvironmentStatus.Unavailable, LocalProjectEnvironmentReader.Read(Path.Combine(link, "child")).Status);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
