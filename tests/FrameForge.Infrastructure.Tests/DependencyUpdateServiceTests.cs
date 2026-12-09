using System.Security.Cryptography;
using System.Text;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class DependencyUpdateServiceTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"dependency-update-test-{Guid.NewGuid():N}");

    public DependencyUpdateServiceTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task PlanShowsExactDiffAndDoesNotWriteUntilApplied()
    {
        var manifest = Write("package.json", """{"dependencies":{"alpha":"^1.0.0"}}""" + "\n");
        var lockFile = Write("package-lock.json", """{"lockfileVersion":3}""" + "\n");
        var service = CreateService();

        var plan = service.CreatePlan(directory, NpmPackage(manifest), "1.4.0");

        Assert.True(plan.CanApply);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(manifest))), plan.ExpectedFingerprint);
        Assert.Contains("-{\"dependencies\":{\"alpha\":\"^1.0.0\"}}", plan.Diff, StringComparison.Ordinal);
        Assert.Contains("+{\"dependencies\":{\"alpha\":\"^1.4.0\"}}", plan.Diff, StringComparison.Ordinal);
        Assert.Equal("""{"dependencies":{"alpha":"^1.0.0"}}""" + "\n", File.ReadAllText(manifest));
        Assert.Contains("Seul le manifeste", plan.Notice, StringComparison.Ordinal);

        await service.ApplyAsync(plan, plan.ExpectedFingerprint!);

        Assert.Equal("""{"dependencies":{"alpha":"^1.4.0"}}""" + "\n", File.ReadAllText(manifest));
        Assert.Equal("""{"lockfileVersion":3}""" + "\n", File.ReadAllText(lockFile));
        Assert.Empty(Directory.GetFiles(directory, ".frameforge-update-*.tmp"));
    }

    [Fact]
    public async Task ChangedFileIsRejectedAfterConfirmationWithoutOverwritingIt()
    {
        var manifest = Write("package.json", """{"dependencies":{"alpha":"^1.0.0"}}""" + "\n");
        var plan = CreateService().CreatePlan(directory, NpmPackage(manifest), "1.4.0");
        File.WriteAllText(manifest, """{"dependencies":{"alpha":"^1.2.0"}}""" + "\n");

        await Assert.ThrowsAsync<IOException>(() =>
            CreateService().ApplyAsync(plan, plan.ExpectedFingerprint!));
        Assert.Equal("""{"dependencies":{"alpha":"^1.2.0"}}""" + "\n", File.ReadAllText(manifest));
    }

    [Fact]
    public async Task ApplyPreservesUtf8BomAndUnixFilePermissions()
    {
        var manifest = Path.Combine(directory, "package.json");
        await File.WriteAllTextAsync(manifest, """{"dependencies":{"alpha":"^1.0.0"}}""", new UTF8Encoding(true));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(manifest, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        var service = CreateService();
        var plan = service.CreatePlan(directory, NpmPackage(manifest), "1.4.0");
        Assert.True(plan.CanApply);
        await service.ApplyAsync(plan, plan.ExpectedFingerprint!);

        var result = await File.ReadAllBytesAsync(manifest);
        Assert.True(result.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.Contains("^1.4.0", Encoding.UTF8.GetString(result), StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(manifest));
        }
    }

    [Fact]
    public void NuGetCommentCannotSubstituteForAChildVersionDeclaration()
    {
        var manifest = Write("app.csproj", """
            <Project>
              <!-- <PackageReference Include="First" Version="1.0.0" /> -->
              <ItemGroup><PackageReference Include="First"><Version>1.0.0</Version></PackageReference></ItemGroup>
            </Project>
            """);
        var package = new PackageUpdateInput("First", PackageEcosystem.NuGet, "1.0.0", null,
            manifest, PackageDeclarationStyle.NuGetReference);

        var plan = CreateService().CreatePlan(directory, package, "1.4.0");

        Assert.False(plan.CanApply);
        Assert.Contains("<!--", File.ReadAllText(manifest), StringComparison.Ordinal);
    }

    [Fact]
    public void CargoMetadataCannotSubstituteForInlineDependencyTable()
    {
        var manifest = Write("Cargo.toml", """
            [package]
            name = "sample"
            [package.metadata]
            serde = "1.0.0"
            [dependencies]
            serde = { version = "1.0.0" }
            """);
        var package = new PackageUpdateInput("serde", PackageEcosystem.Cargo, "1.0.0", null,
            manifest, PackageDeclarationStyle.CargoToml, "serde");

        var plan = CreateService().CreatePlan(directory, package, "1.4.0");

        Assert.False(plan.CanApply);
        Assert.Contains("""serde = "1.0.0" """.TrimEnd(), File.ReadAllText(manifest), StringComparison.Ordinal);
    }

    [Fact]
    public void CargoSimpleDependencyCanBePlannedWithoutChangingMetadata()
    {
        var manifest = Write("Cargo.toml", """
            [package]
            name = "sample"
            [package.metadata]
            serde = "metadata"
            [dependencies]
            serde = "1.0.0"
            """);
        var package = new PackageUpdateInput("serde", PackageEcosystem.Cargo, "1.0.0", null,
            manifest, PackageDeclarationStyle.CargoToml, "serde");

        var plan = CreateService().CreatePlan(directory, package, "1.4.0");

        Assert.True(plan.CanApply);
        Assert.Contains("+serde = \"1.4.0\"", plan.Diff, StringComparison.Ordinal);
    }

    [Fact]
    public void NpmMetadataCannotSubstituteForDependencyValue()
    {
        var manifest = Write("package.json",
            """{"metadata":{"alpha":"1.0.0"},"dependencies":{"alpha":"~1.0.0"}}""");
        var package = new PackageUpdateInput("alpha", PackageEcosystem.Npm, "1.0.0", "1.0.0",
            manifest, PackageDeclarationStyle.NpmManifest);

        var plan = CreateService().CreatePlan(directory, package, "1.4.0");

        Assert.False(plan.CanApply);
    }

    [Fact]
    public async Task ConfirmationMustMatchThePlanFingerprint()
    {
        var manifest = Write("package.json", """{"dependencies":{"alpha":"^1.0.0"}}""" + "\n");
        var plan = CreateService().CreatePlan(directory, NpmPackage(manifest), "1.4.0");

        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().ApplyAsync(plan, "00"));
        Assert.Equal("""{"dependencies":{"alpha":"^1.0.0"}}""" + "\n", File.ReadAllText(manifest));
    }

    [Fact]
    public void RequirementsPlanChangesOnlyAnExactPinnedLineAndPreservesComments()
    {
        var manifest = Write("requirements.txt", "requests==1.0.0 # reviewed\n");
        var package = new PackageUpdateInput("requests", PackageEcosystem.Python, "requests==1.0.0", "1.0.0",
            manifest, PackageDeclarationStyle.PythonRequirements, LineNumber: 1);

        var plan = CreateService().CreatePlan(directory, package, "1.4.0");

        Assert.True(plan.CanApply);
        Assert.Contains("-requests==1.0.0 # reviewed", plan.Diff, StringComparison.Ordinal);
        Assert.Contains("+requests==1.4.0 # reviewed", plan.Diff, StringComparison.Ordinal);
        Assert.Equal("requests==1.0.0 # reviewed\n", File.ReadAllText(manifest));
    }

    [Fact]
    public void NuGetExactRangeIsPreservedByTheManifestPlan()
    {
        var manifest = Write("app.csproj",
            """<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageReference Include="First" Version="[1.0.0]" /></ItemGroup></Project>""");
        var package = new PackageUpdateInput("First", PackageEcosystem.NuGet, "[1.0.0]", null,
            manifest, PackageDeclarationStyle.NuGetReference);

        var plan = CreateService().CreatePlan(directory, package, "1.4.0");

        Assert.True(plan.CanApply);
        Assert.Contains("Version=\"[1.4.0]\"", plan.Diff, StringComparison.Ordinal);
    }

    [Fact]
    public void UnsupportedOrOutsideProjectDestinationsAreNotPlannable()
    {
        var package = NpmPackage(Write("package.json", """{"dependencies":{"alpha":"latest"}}"""));
        var childDirectory = Directory.CreateDirectory(Path.Combine(directory, "child")).FullName;
        var unsupported = CreateService().CreatePlan(directory, package, "1.4.0");
        var outside = CreateService().CreatePlan(childDirectory, NpmPackage(package.DeclarationFile), "1.4.0");

        Assert.False(unsupported.CanApply);
        Assert.Equal(DependencyUpdatePlanStatus.Unsupported, unsupported.Status);
        Assert.False(outside.CanApply);
        Assert.Equal(DependencyUpdatePlanStatus.Unavailable, outside.Status);
    }

    [Fact]
    public void MajorUpdatesAreRejectedEvenWhenAPlanIsRequestedDirectly()
    {
        var manifest = Write("package.json", """{"dependencies":{"alpha":"^1.0.0"}}""");

        var plan = CreateService().CreatePlan(directory, NpmPackage(manifest), "2.0.0");

        Assert.False(plan.CanApply);
        Assert.Contains("même version majeure", plan.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonOfficialOrLocalSourcesRemainUnverifiedWithoutNetwork()
    {
        var package = new PackageUpdateInput("private-package", PackageEcosystem.Cargo, "1.0.0", null,
            Path.Combine(directory, "Cargo.toml"), PackageDeclarationStyle.CargoToml,
            PublicRegistryEligible: false);

        var result = await CreateService().CheckAsync(package, explicitNetworkConsent: true);

        Assert.Equal(PackageRegistryStatus.Unverified, result.Check.RegistryStatus);
        Assert.Equal(PackageAdvisoryStatus.Unverified, result.Check.AdvisoryStatus);
        Assert.Contains("Aucune requête réseau", result.Check.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectInventoryReusesAllFourLocalAnalyzersWithoutNetwork()
    {
        Write("app.csproj", """<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageReference Include="First" Version="1.0.0" /></ItemGroup></Project>""");
        Write("package.json", """{"dependencies":{"alpha":"^1.0.0"}}""");
        Write("requirements.txt", "requests==1.0.0\n");
        Write("Cargo.toml", """
            [package]
            name = "sample"
            [dependencies]
            serde = "1"
            """);

        var inventory = CreateService().AnalyzeProject(directory);

        Assert.Equal(
            [PackageEcosystem.NuGet, PackageEcosystem.Npm, PackageEcosystem.Python, PackageEcosystem.Cargo],
            inventory.Packages.Select(package => package.Ecosystem));
        var python = Assert.Single(inventory.Packages, package => package.Ecosystem == PackageEcosystem.Python);
        Assert.Equal("1.0.0", python.CurrentVersion);
        Assert.Null(python.AdvisoryVersion);
    }

    [Fact]
    public void SymlinkedManifestsAreNotPlannable()
    {
        var target = Write("real.json", """{"dependencies":{"alpha":"^1.0.0"}}""");
        var link = Path.Combine(directory, "package.json");
        File.CreateSymbolicLink(link, target);

        var plan = CreateService().CreatePlan(directory, NpmPackage(link), "1.4.0");

        Assert.False(plan.CanApply);
        Assert.Equal(DependencyUpdatePlanStatus.Unavailable, plan.Status);
        Assert.Equal("""{"dependencies":{"alpha":"^1.0.0"}}""", File.ReadAllText(target));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private DependencyUpdateService CreateService() =>
        new(new PackageRegistryClient(new StubHandler()));

    private string Write(string name, string content)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    private static PackageUpdateInput NpmPackage(string file) =>
        new("alpha", PackageEcosystem.Npm, "^1.0.0", "1.0.0", file, PackageDeclarationStyle.NpmManifest);

    private sealed class StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The update plan must not make network requests.");
    }
}
