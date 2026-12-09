using System.Security.Cryptography;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalPythonDependencyAnalyzerTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"python-test-{Guid.NewGuid():N}");

    public LocalPythonDependencyAnalyzerTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void InventoriesCommonRequirementsWithoutFollowingIncludesOrExecutingTools()
    {
        var marker = Path.Combine(directory, "executed");
        var manifest = Write("requirements.txt", $"""
            # local declaration
            requests>=2.31,<3 ; python_version >= "3.10"  # comment
            Django[async,security]~=5.0
            flask==3.0.0
            """);

        var result = LocalPythonDependencyAnalyzer.Analyze(directory);

        Assert.Equal(PythonAnalysisStatus.Success, result.Status);
        Assert.Equal(manifest, result.ManifestFile);
        Assert.Equal(PythonLockStatus.Missing, result.LockStatus);
        Assert.Equal(["requests", "Django", "flask"], result.Dependencies.Select(dependency => dependency.Name));
        Assert.Equal([2, 3, 4], result.Dependencies.Select(dependency => dependency.LineNumber));
        Assert.Contains("python_version", result.Dependencies[0].DeclaredRequirement);
        Assert.Equal("async,security", result.Dependencies[1].DeclaredRequirement.Split('[', ']')[1]);
        Assert.All(result.Dependencies, dependency =>
        {
            Assert.Equal(PythonDependencyType.Dependency, dependency.Type);
            Assert.Equal(PythonResolutionStatus.Missing, dependency.ResolutionStatus);
            Assert.Null(dependency.ResolvedVersion);
        });
        Assert.NotEmpty(result.Notices);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public void InventoriesPep621RequiredAndOptionalDependencies()
    {
        var manifest = Write("pyproject.toml", """
            [project]
            name = "sample"
            version = "1.0"
            dependencies = ["httpx>=0.27", "attrs"]

            [project.optional-dependencies]
            test = ["pytest>=8", "coverage[toml]"]
            """);

        var result = LocalPythonDependencyAnalyzer.Analyze(directory);

        Assert.Equal(PythonAnalysisStatus.Success, result.Status);
        Assert.Equal(manifest, result.ManifestFile);
        Assert.Equal(["httpx", "attrs", "pytest", "coverage"], result.Dependencies.Select(value => value.Name));
        Assert.Equal(
            [PythonDependencyType.Dependency, PythonDependencyType.Dependency,
                PythonDependencyType.OptionalDependency, PythonDependencyType.OptionalDependency],
            result.Dependencies.Select(value => value.Type));
        Assert.Equal(["test", "test"], result.Dependencies.Skip(2).Select(value => value.Extra));
    }

    [Fact]
    public void ResolvesOnlyUniqueRegistryEntriesFromSupportedLocalUvLock()
    {
        Write("requirements.txt", "requests>=2\nmissing==1\nmulti>=1\n");
        var lockPath = Write("uv.lock", """
            version = 1
            revision = 3
            requires-python = ">=3.10"

            [[package]]
            name = "requests"
            version = "2.32.3"
            source = { registry = "https://pypi.org/simple" }

            [[package]]
            name = "multi"
            version = "1.0.0"
            source = { registry = "https://pypi.org/simple" }

            [[package]]
            name = "multi"
            version = "2.0.0"
            source = { registry = "https://pypi.org/simple" }
            """);

        var result = LocalPythonDependencyAnalyzer.Analyze(directory);

        Assert.Equal(PythonAnalysisStatus.Success, result.Status);
        Assert.Equal(PythonLockStatus.Available, result.LockStatus);
        Assert.Equal(new PythonResolvedVersion("2.32.3", "uv.lock package", lockPath),
            result.Dependencies[0].ResolvedVersion);
        Assert.Equal(PythonResolutionStatus.Missing, result.Dependencies[1].ResolutionStatus);
        Assert.Equal(PythonResolutionStatus.Unsupported, result.Dependencies[2].ResolutionStatus);
    }

    [Theory]
    [InlineData("-r other.txt", PythonAnalysisStatus.Unsupported)]
    [InlineData("--requirement other.txt", PythonAnalysisStatus.Unsupported)]
    [InlineData("--index-url https://example.invalid", PythonAnalysisStatus.Unsupported)]
    [InlineData("-e ../local", PythonAnalysisStatus.Unsupported)]
    [InlineData("git+https://example.invalid/repo.git", PythonAnalysisStatus.Unsupported)]
    [InlineData("pkg @ https://example.invalid/pkg.whl", PythonAnalysisStatus.Unsupported)]
    [InlineData("pkg==not a version", PythonAnalysisStatus.Invalid)]
    [InlineData("pkg>=", PythonAnalysisStatus.Invalid)]
    [InlineData("pkg>=1,,<2", PythonAnalysisStatus.Invalid)]
    [InlineData("pkg; python_version and", PythonAnalysisStatus.Invalid)]
    public void RejectsUnsupportedOrMalformedRequirements(string declaration, PythonAnalysisStatus expected)
    {
        Write("requirements.txt", declaration);
        AssertFailure(expected, directory);
    }

    [Theory]
    [InlineData("""
        [project]
        name = "sample"
        dynamic = ["dependencies"]
        """, PythonAnalysisStatus.Unsupported)]
    [InlineData("""
        [project]
        name = "sample"
        dependencies = ["pkg @ https://example.invalid/pkg.whl"]
        """, PythonAnalysisStatus.Unsupported)]
    [InlineData("""
        [project]
        name = "sample"
        dependencies = [1]
        """, PythonAnalysisStatus.Invalid)]
    [InlineData("""
        [project]
        name = "sample"
        dependencies = ["pkg>=not a version"]
        """, PythonAnalysisStatus.Invalid)]
    [InlineData("""
        [project]
        name = "sample"
        dependencies = ["Demo_Pkg>=1", "demo-pkg<3"]
        """, PythonAnalysisStatus.Ambiguous)]
    public void RejectsDynamicMalformedAndDuplicatePep621Metadata(string toml, PythonAnalysisStatus expected)
    {
        Write("pyproject.toml", toml);
        AssertFailure(expected, directory);
    }

    [Fact]
    public void RejectsAmbiguousInputsAndMalformedUvLocks()
    {
        Write("requirements.txt", "requests>=2\n");
        Write("pyproject.toml", "[project]\ndependencies = []\n");
        AssertFailure(PythonAnalysisStatus.Ambiguous, directory);

        File.Delete(Path.Combine(directory, "pyproject.toml"));
        Write("uv.lock", "version = 2\nrevision = 3\n");
        AssertFailure(PythonAnalysisStatus.Unsupported, directory);
    }

    [Fact]
    public void BoundsSizesLineCountsDepthAndLockItems()
    {
        var manifest = Write("requirements.txt", new string('a', 4097));
        AssertFailure(PythonAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, string.Join('\n', Enumerable.Repeat("# line", 10_001)));
        AssertFailure(PythonAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, new string(' ', 1_048_577));
        AssertFailure(PythonAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, "pkg>=1\n");
        var lockPath = Write("uv.lock", new string(' ', 8_388_609));
        AssertFailure(PythonAnalysisStatus.Invalid, directory);
        File.WriteAllText(lockPath, "data = " + new string('[', 65) + "0" + new string(']', 65));
        AssertFailure(PythonAnalysisStatus.Invalid, directory);
        File.Delete(lockPath);
        File.Delete(manifest);
        Write("pyproject.toml", "[project]\ndependencies = [" + string.Join(',', Enumerable.Repeat("\"pkg\"", 10_001)) + "]");
        AssertFailure(PythonAnalysisStatus.Invalid, directory);
    }

    [Fact]
    public void RejectsSymbolicLinksAndNeverChangesInputFiles()
    {
        var manifest = Write("requirements.txt", "requests>=2\n");
        var lockPath = Write("uv.lock", """
            version = 1
            revision = 3
            [[package]]
            name = "requests"
            version = "2.32.3"
            source = { registry = "https://pypi.org/simple" }
            """);
        var before = Directory.GetFiles(directory).ToDictionary(path => path, path => SHA256.HashData(File.ReadAllBytes(path)));

        Assert.Equal(PythonAnalysisStatus.Success, LocalPythonDependencyAnalyzer.Analyze(manifest).Status);
        Assert.Equal(before.Keys.Order(), Directory.GetFiles(directory).Order());
        foreach (var (path, hash) in before)
        {
            Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(path)));
        }

        if (!OperatingSystem.IsWindows())
        {
            File.Delete(lockPath);
            File.CreateSymbolicLink(lockPath, manifest);
            AssertFailure(PythonAnalysisStatus.Unavailable, manifest);
        }
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static void AssertFailure(PythonAnalysisStatus status, string path)
    {
        var result = LocalPythonDependencyAnalyzer.Analyze(path);
        Assert.Equal(status, result.Status);
        Assert.Null(result.ManifestFile);
        Assert.Null(result.LockStatus);
        Assert.Empty(result.Dependencies);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
