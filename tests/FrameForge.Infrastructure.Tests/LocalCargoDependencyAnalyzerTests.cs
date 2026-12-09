using System.Security.Cryptography;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalCargoDependencyAnalyzerTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"cargo-test-{Guid.NewGuid():N}");

    public LocalCargoDependencyAnalyzerTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void InventoriesNormalDevBuildAndTargetDeclarationsIncludingAliases()
    {
        var manifest = Write("Cargo.toml", """
            [package]
            name = "sample"
            version = "0.1.0"
            build = "never-run.rs"

            [dependencies]
            serde = { version = "1", features = ["derive"], optional = true }
            alias = { package = "actual", version = "^2.0" }
            [dev-dependencies]
            serde = "1"
            [build-dependencies]
            cc = "~1.0"
            [target.'cfg(unix)'.dependencies]
            libc = ">=0.2, <1"
            [target.x86_64-pc-windows-msvc.build-dependencies]
            winres = "0.1"
            """);

        var result = LocalCargoDependencyAnalyzer.Analyze(manifest);

        Assert.Equal(CargoAnalysisStatus.Success, result.Status);
        Assert.Equal(manifest, result.ManifestFile);
        Assert.Equal(CargoLockStatus.Missing, result.LockStatus);
        Assert.Equal(["serde", "actual", "serde", "cc", "libc", "winres"], result.Dependencies.Select(value => value.Name));
        Assert.Equal("alias", result.Dependencies[1].DeclaredName);
        Assert.Equal("^2.0", result.Dependencies[1].DeclaredVersion);
        Assert.True(result.Dependencies[0].Optional);
        Assert.Equal(
            [CargoDependencyType.Dependency, CargoDependencyType.Dependency, CargoDependencyType.DevDependency,
                CargoDependencyType.BuildDependency, CargoDependencyType.Dependency, CargoDependencyType.BuildDependency],
            result.Dependencies.Select(value => value.Type));
        Assert.Equal([null, null, null, null, "cfg(unix)", "x86_64-pc-windows-msvc"],
            result.Dependencies.Select(value => value.Target));
        Assert.All(result.Dependencies, value =>
        {
            Assert.Equal(manifest, value.DeclarationFile);
            Assert.Equal(CargoResolutionStatus.Missing, value.ResolutionStatus);
            Assert.Null(value.ResolvedVersion);
        });
        Assert.NotEmpty(result.Notices);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ResolvesOnlyUniqueCratesIoPackagesWithoutPromotingTransitives(int format)
    {
        Write("Cargo.toml", """
            [package]
            name = "sample"
            [dependencies]
            alias = { package = "actual", version = "1" }
            missing = "1"
            multi = "1"
            local = "1"
            other = "1"
            mixed = "1"
            """);
        var lockPath = Write("Cargo.lock", $"""
            version = {format}
            [[package]]
            name = "sample"
            version = "0.1.0"
            dependencies = ["actual", "multi 1.0.0"]
            {LockPackage("actual", "1.2.3-beta.1+build")}
            checksum = "{new string('a', 64)}"
            {LockPackage("transitive", "9.0.0")}
            {LockPackage("multi", "1.0.0")}
            {LockPackage("multi", "2.0.0")}
            [[package]]
            name = "local"
            version = "1.0.0"
            {LockPackage("other", "1.0.0", "git+https://example.invalid/repo#abc")}
            {LockPackage("mixed", "1.0.0")}
            {LockPackage("mixed", "1.0.0", "registry+https://example.invalid/index")}
            """);

        var result = LocalCargoDependencyAnalyzer.Analyze(directory);

        Assert.Equal(CargoAnalysisStatus.Success, result.Status);
        Assert.Equal(CargoLockStatus.Available, result.LockStatus);
        Assert.Equal(6, result.Dependencies.Count);
        Assert.Equal(CargoResolutionStatus.Resolved, result.Dependencies[0].ResolutionStatus);
        Assert.Equal(new CargoResolvedVersion("1.2.3-beta.1+build", lockPath), result.Dependencies[0].ResolvedVersion);
        Assert.Equal(CargoResolutionStatus.Missing, result.Dependencies[1].ResolutionStatus);
        Assert.All(result.Dependencies.Skip(2), value =>
        {
            Assert.Equal(CargoResolutionStatus.Unsupported, value.ResolutionStatus);
            Assert.Null(value.ResolvedVersion);
        });
    }

    [Fact]
    public void InventoriesUnsupportedSourcesAndWorkspaceInheritanceWithoutFollowingThem()
    {
        Write("Cargo.toml", """
            [package]
            name = "sample"
            [dependencies]
            inherited = { workspace = true, features = ["extra"] }
            local = { path = "../do-not-read", version = "1" }
            repo = { git = "https://example.invalid/repo", rev = "abc" }
            private = { registry = "private", version = "1" }
            """);
        Write("Cargo.lock", $"""
            version = 4
            {LockPackage("inherited", "1.0.0")}
            {LockPackage("local", "1.0.0")}
            {LockPackage("repo", "1.0.0")}
            {LockPackage("private", "1.0.0")}
            """);

        var result = LocalCargoDependencyAnalyzer.Analyze(directory);

        Assert.Equal(CargoAnalysisStatus.Success, result.Status);
        Assert.Equal(4, result.Dependencies.Count);
        Assert.Equal([CargoDependencySource.Workspace, CargoDependencySource.Path, CargoDependencySource.Git,
            CargoDependencySource.Registry], result.Dependencies.Select(value => value.Source));
        Assert.All(result.Dependencies, value =>
        {
            Assert.Equal(CargoResolutionStatus.Unsupported, value.ResolutionStatus);
            Assert.Null(value.ResolvedVersion);
            Assert.Contains(result.Notices, notice => notice.Contains(value.DeclaredName, StringComparison.Ordinal));
        });
        Assert.Null(result.Dependencies[0].DeclaredVersion);
    }

    [Theory]
    [InlineData("serde = { version = 1 }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = 'not a version'", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = ''", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = '1.*.3'", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = '>=*'", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = '01.2'", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = '1.2.3-01'", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { version = '1', optional = 'true' }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { version = '1', features = [1] }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { workspace = false }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { workspace = true, version = '1' }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { version = '1', path = 'local', git = 'url' }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { version = '1', branch = 'main' }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { git = 'url', rev = 'a', tag = 'b' }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { unknown = 'x', version = '1' }", CargoAnalysisStatus.Unsupported)]
    [InlineData("serde = '1'\nserde = '2'", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { version = '1', version = '2' }", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = '1'\n'serde' = '2'", CargoAnalysisStatus.Invalid)]
    [InlineData("serde = { package = '../invalid', version = '1' }", CargoAnalysisStatus.Invalid)]
    public void RejectsMalformedDuplicateAndUnknownDependencyProperties(string declarations, CargoAnalysisStatus status)
    {
        Write("Cargo.toml", "[package]\nname = 'sample'\n[dependencies]\n" + declarations);
        AssertFailure(status, directory);
    }

    [Fact]
    public void ReadsQuotedDottedKeysAndWildcardVersionsWithNoLock()
    {
        Write("Cargo.toml", """"
            [package]
            name = "sample"
            description = """Description with "quotes"."""
            [dependencies]
            one = "*"
            two = "1.*"
            three = "1.2.x"
            [target."cfg(target_os = \"linux\")".dev-dependencies]
            four.version = "1.2.3"
            """");

        var result = LocalCargoDependencyAnalyzer.Analyze(directory);

        Assert.Equal(CargoAnalysisStatus.Success, result.Status);
        Assert.Equal(["*", "1.*", "1.2.x", "1.2.3"], result.Dependencies.Select(value => value.DeclaredVersion));
        Assert.Equal("cfg(target_os = \"linux\")", result.Dependencies[3].Target);
        Assert.Equal(CargoDependencyType.DevDependency, result.Dependencies[3].Type);
        Assert.All(result.Dependencies, value => Assert.Equal(CargoResolutionStatus.Missing, value.ResolutionStatus));
    }

    [Theory]
    [InlineData("[workspace]\nmembers = ['one', 'two']", CargoAnalysisStatus.Ambiguous)]
    [InlineData("[package]\nname = 'sample'\nworkspace = '..'", CargoAnalysisStatus.Ambiguous)]
    [InlineData("[package]\nname = 'sample'\n[patch.crates-io]\npkg = { path = 'local' }", CargoAnalysisStatus.Unsupported)]
    [InlineData("[package]\nname = 'sample'\n[replace]\n'pkg:1.0.0' = { path = 'local' }", CargoAnalysisStatus.Unsupported)]
    [InlineData("[package]\nname = 'sample'\n[target]\nunix = 1", CargoAnalysisStatus.Invalid)]
    [InlineData("[package]\nname = 'sample'\nworkspace = 1", CargoAnalysisStatus.Invalid)]
    [InlineData("[package]\nname = 'sample'\n[dev_dependencies]\nserde = '1'", CargoAnalysisStatus.Unsupported)]
    [InlineData("[package]\nname = 'sample'\n[dependencies]\nserde = '1'\n[dependencies]\ncc = '1'", CargoAnalysisStatus.Invalid)]
    public void RejectsAmbiguousWorkspacesOverridesAndInvalidSections(string toml, CargoAnalysisStatus status)
    {
        Write("Cargo.toml", toml);
        AssertFailure(status, directory);
    }

    [Fact]
    public void RejectsParentWorkspacesRatherThanGuessingMemberOrLock()
    {
        Write("Cargo.toml", "[workspace]\nmembers = ['member']\n");
        Directory.CreateDirectory(Path.Combine(directory, "member"));
        var manifest = Write("member/Cargo.toml", "[package]\nname = 'member'\n[dependencies]\nserde = '1'");
        Write("Cargo.lock", "invalid parent lock must not be used");

        AssertFailure(CargoAnalysisStatus.Ambiguous, manifest);
    }

    [Theory]
    [InlineData("version = 5", CargoAnalysisStatus.Unsupported)]
    [InlineData("version = 4\npackage = []", CargoAnalysisStatus.Invalid)]
    [InlineData("version = 4\n[[package]]\nname = 'pkg'\nversion = 'invalid'", CargoAnalysisStatus.Invalid)]
    [InlineData("version = 4\n[[package]]\nname = 'pkg'\nversion = '1.0.0'\nsource = 12", CargoAnalysisStatus.Invalid)]
    [InlineData("version = 4\n[[package]]\nname = 'pkg'\nversion = '1.0.0'\ndependencies = 12", CargoAnalysisStatus.Invalid)]
    [InlineData("version = 4\n[[package]]\nname = 'pkg'\nversion = '1.0.0'\nchecksum = 'bad'", CargoAnalysisStatus.Invalid)]
    [InlineData("version = 4\n[[package]]\nname = 'pkg'\nversion = '1.0.0'\nversion = '2.0.0'", CargoAnalysisStatus.Invalid)]
    public void RejectsMalformedAndUnsupportedLocks(string toml, CargoAnalysisStatus status)
    {
        Write("Cargo.toml", "[package]\nname = 'sample'\n[dependencies]\npkg = '1'");
        Write("Cargo.lock", toml);
        AssertFailure(status, directory);
    }

    [Fact]
    public void RejectsDuplicateLockIdentitiesEvenWhenTransitive()
    {
        Write("Cargo.toml", "[package]\nname = 'sample'");
        Write("Cargo.lock", $"version = 4\n{LockPackage("transitive", "1.0.0")}\n{LockPackage("transitive", "1.0.0")}");
        AssertFailure(CargoAnalysisStatus.Ambiguous, directory);
    }

    [Fact]
    public void BoundsFileSizesContainerDepthDottedDepthAndItemCounts()
    {
        var manifest = Write("Cargo.toml", new string(' ', 1_048_577));
        AssertFailure(CargoAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, "[package]\nname = 'sample'");
        var lockPath = Write("Cargo.lock", new string(' ', 8_388_609));
        AssertFailure(CargoAnalysisStatus.Invalid, directory);
        File.Delete(lockPath);

        File.WriteAllText(manifest, "data = " + new string('[', 65) + "0" + new string(']', 65));
        AssertFailure(CargoAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, string.Join('.', Enumerable.Repeat("a", 66)) + " = 0");
        AssertFailure(CargoAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, "[package]\nname = 'sample'\n[dependencies]\n"
            + string.Join('\n', Enumerable.Range(0, 10_001).Select(index => $"pkg{index} = '1'")));
        AssertFailure(CargoAnalysisStatus.Invalid, directory);
        File.WriteAllText(manifest, "[package]\nname = 'sample'");
        File.WriteAllText(lockPath, "version = 4\n" + string.Join('\n',
            Enumerable.Range(0, 3000).Select(index => LockPackage($"pkg{index}", "1.0.0"))));
        AssertFailure(CargoAnalysisStatus.Invalid, directory);
    }

    [Fact]
    public void RejectsInvalidPathsNonUtf8AndNonManifestInputs()
    {
        AssertFailure(CargoAnalysisStatus.Invalid, "relative");
        AssertFailure(CargoAnalysisStatus.Invalid, "");
        AssertFailure(CargoAnalysisStatus.Invalid, null!);
        AssertFailure(CargoAnalysisStatus.Invalid, "//host/share");
        AssertFailure(CargoAnalysisStatus.Missing, directory);
        AssertFailure(CargoAnalysisStatus.Unsupported, Write("other.toml", ""));
        var manifest = Write("Cargo.toml", "");
        File.WriteAllBytes(manifest, [0xff, 0xff]);
        AssertFailure(CargoAnalysisStatus.Invalid, manifest);
    }

    [Fact]
    public void IsReadOnlyAndRejectsManifestLockAndAncestorLinks()
    {
        var manifest = Write("Cargo.toml", "[package]\nname = 'sample'\nbuild = 'never-run.rs'\n[dependencies]\npkg = '1'");
        var lockPath = Write("Cargo.lock", $"version = 4\n{LockPackage("pkg", "1.2.3")}");
        Write("never-run.rs", """compile_error!("must never run");""");
        var before = Directory.GetFiles(directory).ToDictionary(path => path, path => SHA256.HashData(File.ReadAllBytes(path)));

        Assert.Equal(CargoAnalysisStatus.Success, LocalCargoDependencyAnalyzer.Analyze(directory).Status);
        Assert.Equal(before.Keys.Order(), Directory.GetFiles(directory).Order());
        foreach (var (path, hash) in before)
        {
            Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(path)));
        }

        if (!OperatingSystem.IsWindows())
        {
            File.Delete(lockPath);
            File.CreateSymbolicLink(lockPath, manifest);
            AssertFailure(CargoAnalysisStatus.Unavailable, directory);
            File.Delete(lockPath);
            File.Delete(manifest);
            File.CreateSymbolicLink(manifest, Path.Combine(directory, "absent"));
            AssertFailure(CargoAnalysisStatus.Unavailable, directory);
            File.Delete(manifest);
            Directory.CreateSymbolicLink(Path.Combine(directory, "linked"), directory);
            AssertFailure(CargoAnalysisStatus.Unavailable, Path.Combine(directory, "linked"));
            Directory.Delete(Path.Combine(directory, "linked"));
        }
    }

    private static string LockPackage(string name, string version,
        string source = "registry+https://github.com/rust-lang/crates.io-index") => $"""
        [[package]]
        name = "{name}"
        version = "{version}"
        source = "{source}"
        """;

    private string Write(string name, string content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static void AssertFailure(CargoAnalysisStatus status, string path)
    {
        var result = LocalCargoDependencyAnalyzer.Analyze(path);
        Assert.Equal(status, result.Status);
        Assert.Null(result.ManifestFile);
        Assert.Null(result.LockStatus);
        Assert.Empty(result.Dependencies);
        Assert.NotEmpty(result.Notices);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
