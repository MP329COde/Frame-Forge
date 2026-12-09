using System.Security.Cryptography;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalNpmDependencyAnalyzerTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"npm-test-{Guid.NewGuid():N}");

    public LocalNpmDependencyAnalyzerTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void InventoriesEveryDeclarationWithoutExecutingScripts()
    {
        var manifest = Write("package.json", """
            {"scripts":{"install":"touch executed"},
             "dependencies":{"alpha":"^1.0.0","@scope/pkg":"npm:other@^2"},
             "devDependencies":{"alpha":"~1.1","dev":"file:../dev"},
             "optionalDependencies":{"opt":"*"},"peerDependencies":{"peer":">=1"}}
            """);
        var result = LocalNpmDependencyAnalyzer.Analyze(directory);
        Assert.Equal(NpmAnalysisStatus.Success, result.Status);
        Assert.Equal(manifest, result.ManifestFile);
        Assert.Equal(NpmLockStatus.Missing, result.LockStatus);
        Assert.Equal(["alpha", "@scope/pkg", "alpha", "dev", "opt", "peer"], result.Dependencies.Select(d => d.Name));
        Assert.Equal([NpmDependencyType.Dependency, NpmDependencyType.Dependency, NpmDependencyType.DevDependency,
            NpmDependencyType.DevDependency, NpmDependencyType.OptionalDependency, NpmDependencyType.PeerDependency],
            result.Dependencies.Select(d => d.Type));
        Assert.Equal("npm:other@^2", result.Dependencies[1].DeclaredVersion);
        Assert.All(result.Dependencies, d =>
        {
            Assert.Equal(manifest, d.DeclarationFile);
            Assert.Equal(NpmResolutionStatus.Missing, d.ResolutionStatus);
            Assert.Null(d.ResolvedVersion);
        });
        Assert.NotEmpty(result.Notices);
        Assert.False(File.Exists(Path.Combine(directory, "executed")));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ResolvesOnlyRootEntriesForDeclaredPackages(int version)
    {
        Write("package.json", """{"dependencies":{"alpha":"^1","@scope/pkg":"*","missing":"*","linked":"*"}}""");
        var json = version == 1
            ? """{"lockfileVersion":1,"dependencies":{"alpha":{"version":"1.2.3","dependencies":{"missing":{"version":"9.0.0"}}},"@scope/pkg":{"version":"2.0.0"},"other":{"version":"3.0.0"},"linked":{"version":"file:../linked"}}}"""
            : """{"lockfileVersion":VERSION,"packages":{"":{"name":"root"},"node_modules/alpha":{"version":"1.2.3"},"node_modules/@scope/pkg":{"version":"2.0.0"},"node_modules/other":{"version":"3.0.0"},"node_modules/other/node_modules/missing":{"version":"9.0.0"},"node_modules/linked":{"link":true,"resolved":"../linked"}}}""".Replace("VERSION", version.ToString(), StringComparison.Ordinal);
        var lockPath = Write("package-lock.json", json);
        var result = LocalNpmDependencyAnalyzer.Analyze(directory);
        Assert.Equal(NpmAnalysisStatus.Success, result.Status);
        Assert.Equal(NpmLockStatus.Available, result.LockStatus);
        Assert.Equal(4, result.Dependencies.Count);
        Assert.Equal(new NpmResolvedVersion("1.2.3", "node_modules/alpha", lockPath), result.Dependencies[0].ResolvedVersion);
        Assert.Equal("2.0.0", result.Dependencies[1].ResolvedVersion!.Version);
        Assert.Equal(NpmResolutionStatus.Missing, result.Dependencies[2].ResolutionStatus);
        Assert.Equal(NpmResolutionStatus.Unsupported, result.Dependencies[3].ResolutionStatus);
    }

    [Theory]
    [InlineData("relative", NpmAnalysisStatus.Invalid)]
    [InlineData("//host/share/package.json", NpmAnalysisStatus.Invalid)]
    [InlineData(@"\\host\share\package.json", NpmAnalysisStatus.Invalid)]
    public void RejectsNonLocalPaths(string path, NpmAnalysisStatus status) => AssertFailure(status, path);

    [Fact]
    public void ReportsMissingAndUnsupportedFiles()
    {
        AssertFailure(NpmAnalysisStatus.Missing, directory);
        var other = Write("other.json", "{}");
        AssertFailure(NpmAnalysisStatus.Unsupported, other);
        Write("package.json", "{}");
        Write("npm-shrinkwrap.json", "{}");
        AssertFailure(NpmAnalysisStatus.Unsupported, directory);
    }

    [Fact]
    public void AcceptsEmptyVersionOneLock()
    {
        Write("package.json", "{}");
        Write("package-lock.json", """{"lockfileVersion":1}""");
        var result = LocalNpmDependencyAnalyzer.Analyze(directory);
        Assert.Equal(NpmAnalysisStatus.Success, result.Status);
        Assert.Equal(NpmLockStatus.Available, result.LockStatus);
        Assert.Empty(result.Dependencies);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"dependencies":[] }""")]
    [InlineData("""{"dependencies":{"a":1}}""")]
    [InlineData("""{"dependencies":{"../a":"1"}}""")]
    [InlineData("""{"dependencies":{"a":""}}""")]
    [InlineData("""{"dependencies":{"a":"1","a":"2"}}""")]
    [InlineData("""{"unrelated":{"x":1,"x":2}}""")]
    public void RejectsInvalidManifests(string json)
    {
        Write("package.json", json);
        AssertFailure(NpmAnalysisStatus.Invalid, directory);
    }

    [Theory]
    [InlineData("{", NpmAnalysisStatus.Invalid)]
    [InlineData("""{"lockfileVersion":"1","dependencies":{}}""", NpmAnalysisStatus.Invalid)]
    [InlineData("""{"lockfileVersion":4,"packages":{}}""", NpmAnalysisStatus.Unsupported)]
    [InlineData("""{"lockfileVersion":3,"packages":[]}""", NpmAnalysisStatus.Invalid)]
    [InlineData("""{"lockfileVersion":3,"packages":{"node_modules/a":{"version":4}}}""", NpmAnalysisStatus.Invalid)]
    [InlineData("""{"lockfileVersion":3,"packages":{"node_modules/a":{"link":"yes"}}}""", NpmAnalysisStatus.Invalid)]
    [InlineData("""{"lockfileVersion":1,"dependencies":{"a":{"version":"1.0.0","dependencies":[]}}}""", NpmAnalysisStatus.Invalid)]
    [InlineData("""{"lockfileVersion":3,"packages":{"node_modules/a":{"dependencies":{"b":1}}}}""", NpmAnalysisStatus.Invalid)]
    [InlineData("""{"lockfileVersion":3,"packages":{},"packages":{}}""", NpmAnalysisStatus.Invalid)]
    public void RejectsInvalidOrUnsupportedLocks(string json, NpmAnalysisStatus status)
    {
        Write("package.json", """{"dependencies":{"a":"1"}}""");
        Write("package-lock.json", json);
        AssertFailure(status, directory);
    }

    [Fact]
    public void BoundsDocumentSizesDepthAndItems()
    {
        var manifest = Write("package.json", new string(' ', 1_048_577));
        AssertFailure(NpmAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, "{}");
        var lockPath = Write("package-lock.json", new string(' ', 8_388_609));
        AssertFailure(NpmAnalysisStatus.Invalid, directory);
        File.WriteAllText(lockPath, """{"data":""" + new string('[', 65) + "0" + new string(']', 65) + "}");
        AssertFailure(NpmAnalysisStatus.Invalid, directory);
        File.WriteAllText(lockPath, """{"data":[""" + string.Join(',', Enumerable.Repeat("0", 100_001)) + "]}");
        AssertFailure(NpmAnalysisStatus.Invalid, directory);
    }

    [Fact]
    public void RejectsLinksAndDoesNotChangeFiles()
    {
        var manifest = Write("package.json", """{"dependencies":{"a":"^1"}}""");
        var lockPath = Write("package-lock.json", """{"lockfileVersion":3,"packages":{"":{"name":"app"},"node_modules/a":{"version":"1.0.0"}}}""");
        var before = Directory.GetFiles(directory).ToDictionary(path => path, path => SHA256.HashData(File.ReadAllBytes(path)));
        Assert.Equal(NpmAnalysisStatus.Success, LocalNpmDependencyAnalyzer.Analyze(manifest).Status);
        Assert.Equal(before.Keys.Order(), Directory.GetFiles(directory).Order());
        foreach (var (path, hash) in before)
        {
            Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(path)));
        }

        if (!OperatingSystem.IsWindows())
        {
            File.Delete(lockPath);
            File.CreateSymbolicLink(lockPath, manifest);
            AssertFailure(NpmAnalysisStatus.Unavailable, manifest);
            File.Delete(lockPath);
            File.Delete(manifest);
            var other = Write("other.json", "{}");
            File.CreateSymbolicLink(manifest, other);
            AssertFailure(NpmAnalysisStatus.Unavailable, manifest);
            File.Delete(manifest);
            var alias = Path.Combine(directory, "alias");
            Directory.CreateSymbolicLink(alias, directory);
            AssertFailure(NpmAnalysisStatus.Unavailable, Path.Combine(alias, "package.json"));
            Directory.Delete(alias);
        }
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static void AssertFailure(NpmAnalysisStatus status, string path)
    {
        var result = LocalNpmDependencyAnalyzer.Analyze(path);
        Assert.Equal(status, result.Status);
        Assert.Null(result.ManifestFile);
        Assert.Null(result.LockStatus);
        Assert.Empty(result.Dependencies);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
