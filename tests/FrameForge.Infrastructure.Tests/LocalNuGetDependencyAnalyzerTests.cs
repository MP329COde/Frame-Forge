using System.Security.Cryptography;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalNuGetDependencyAnalyzerTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"nuget-test-{Guid.NewGuid():N}");

    public LocalNuGetDependencyAnalyzerTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void InventoriesLiteralDeclarationsWithoutEvaluatingOrExecutingProject()
    {
        var marker = Path.Combine(directory, "executed");
        var project = WriteProject($"""
            <ItemGroup Condition="'$(TargetFramework)' == 'net10.0'">
              <PackageReference Include="First" Version="[1.0,2.0)" />
              <PackageReference Include="Second"><Version>$(SomeVersion)</Version></PackageReference>
            </ItemGroup>
            <Target Name="Danger" BeforeTargets="Restore"><WriteLinesToFile File="{marker}" Lines="bad" /></Target>
            """);

        var result = LocalNuGetDependencyAnalyzer.Analyze(directory);

        Assert.Equal(NuGetAnalysisStatus.Success, result.Status);
        Assert.Equal(project, result.ProjectFile);
        Assert.Equal(["First", "Second"], result.Dependencies.Select(package => package.Id));
        Assert.Equal(["[1.0,2.0)", "$(SomeVersion)"], result.Dependencies.Select(package => package.DeclaredVersion));
        Assert.All(result.Dependencies, package =>
        {
            Assert.Equal(NuGetVersionSource.PackageReference, package.VersionSource);
            Assert.Contains("TargetFramework", package.Condition);
            Assert.Empty(package.ResolvedVersions);
        });
        Assert.NotEmpty(result.Notices);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public void UsesNearestCentralFileAndHonorsBothFormsOfOverride()
    {
        Write("Directory.Packages.props", """
            <Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
            <ItemGroup><PackageVersion Include="Wrong" Version="9.0" /></ItemGroup></Project>
            """);
        var child = Path.Combine(directory, "child");
        Directory.CreateDirectory(child);
        var central = Write(Path.Combine("child", "Directory.Packages.props"), """
            <Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
            <ItemGroup>
              <PackageVersion Include="first"><Version>1.2.3</Version></PackageVersion>
              <PackageVersion Include="Second" Version="2.0" />
            </ItemGroup></Project>
            """);
        var project = Write(Path.Combine("child", "App.fsproj"), """
            <Project><ItemGroup>
              <PackageReference Include="First" />
              <PackageReference Include="Second" VersionOverride="3.0" />
              <PackageReference Include="Third"><VersionOverride>4.0</VersionOverride></PackageReference>
            </ItemGroup></Project>
            """);

        var result = LocalNuGetDependencyAnalyzer.Analyze(child);

        Assert.Equal(NuGetAnalysisStatus.Success, result.Status);
        Assert.Equal(["1.2.3", "3.0", "4.0"], result.Dependencies.Select(package => package.DeclaredVersion));
        Assert.Equal(NuGetVersionSource.CentralPackageVersion, result.Dependencies[0].VersionSource);
        Assert.Equal(central, result.Dependencies[0].DeclarationFile);
        Assert.All(result.Dependencies.Skip(1), package =>
        {
            Assert.Equal(NuGetVersionSource.VersionOverride, package.VersionSource);
            Assert.Equal(project, package.DeclarationFile);
        });
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public void ProjectManagementSettingTakesPrecedenceOverCentralSetting(string enabled)
    {
        Write("Directory.Packages.props", """
            <Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
            <ItemGroup><PackageVersion Include="First" Version="2.0" /></ItemGroup></Project>
            """);
        WriteProject(enabled == "false"
            ? """<ItemGroup><PackageReference Include="First" Version="1.0" /></ItemGroup>"""
            : """<ItemGroup><PackageReference Include="First" /></ItemGroup>""", enabled);
        var result = LocalNuGetDependencyAnalyzer.Analyze(directory);
        Assert.Equal(NuGetAnalysisStatus.Success, result.Status);
        Assert.Equal(enabled == "false" ? "1.0" : "2.0", Assert.Single(result.Dependencies).DeclaredVersion);
    }

    [Fact]
    public void SeparatesDeclaredAndResolvedVersionsBySourceAndTargetWithoutTransitivePackages()
    {
        WriteProject("""<ItemGroup><PackageReference Include="First" Version="[1.0,3.0)" /></ItemGroup>""");
        Write("obj/project.assets.json", """
            {"version":3,"libraries":{},"targets":{
              "net10.0":{"first/1.5.0":{"type":"package"},"Other/7.0":{"type":"package"},"Project/1.0":{"type":"project"}},
              "net10.0/osx-arm64":{"First/1.6.0":{"type":"package"}}
            }}
            """);
        Write("packages.lock.json", """
            {"version":1,"dependencies":{"net10.0":{
              "First":{"type":"Direct","requested":"[1.0,3.0)","resolved":"1.4.0"},
              "Other":{"type":"Transitive","resolved":"7.0"}
            }}}
            """);

        var result = LocalNuGetDependencyAnalyzer.Analyze(directory);
        Assert.Equal(NuGetAnalysisStatus.Success, result.Status);
        var package = Assert.Single(result.Dependencies);
        Assert.Equal("[1.0,3.0)", package.DeclaredVersion);
        Assert.Equal(["1.5.0", "1.6.0", "1.4.0"], package.ResolvedVersions.Select(value => value.Version));
        Assert.Equal(["net10.0", "net10.0/osx-arm64", "net10.0"], package.ResolvedVersions.Select(value => value.Target));
        Assert.EndsWith("packages.lock.json", package.ResolvedVersions[2].SourceFile);
    }

    [Fact]
    public void ReportsMissingAmbiguousAndUnsupportedInputsRatherThanEmptySuccess()
    {
        AssertFailure(NuGetAnalysisStatus.Invalid, "relative");
        AssertFailure(NuGetAnalysisStatus.Invalid, @"\\example.invalid\share\App.csproj");
        AssertFailure(NuGetAnalysisStatus.Invalid, "//example.invalid/share/App.csproj");
        AssertFailure(NuGetAnalysisStatus.Missing, directory);
        AssertFailure(NuGetAnalysisStatus.Missing, Path.Combine(directory, "absent"));
        Write("package.json", "{}");
        AssertFailure(NuGetAnalysisStatus.Unsupported, Path.Combine(directory, "package.json"));
        var first = WriteProject("");
        Write("Other.vbproj", "<Project />");
        AssertFailure(NuGetAnalysisStatus.Ambiguous, directory);
        Assert.Equal(NuGetAnalysisStatus.Success, LocalNuGetDependencyAnalyzer.Analyze(first).Status);
    }

    [Theory]
    [InlineData("<Project>", NuGetAnalysisStatus.Invalid)]
    [InlineData("<NotProject />", NuGetAnalysisStatus.Invalid)]
    [InlineData("""<!DOCTYPE Project [<!ENTITY x SYSTEM "https://example.invalid/secret">]><Project>&x;</Project>""", NuGetAnalysisStatus.Invalid)]
    [InlineData("""<Project><ItemGroup><PackageReference Include="First" /></ItemGroup></Project>""", NuGetAnalysisStatus.Unsupported)]
    [InlineData("""<Project><ItemGroup><PackageReference Include="$(Package)" Version="1.0" /></ItemGroup></Project>""", NuGetAnalysisStatus.Unsupported)]
    [InlineData("""<Project><ItemGroup><PackageReference Update="First" Version="1.0" /></ItemGroup></Project>""", NuGetAnalysisStatus.Unsupported)]
    [InlineData("""<Project><ItemGroup><PackageReference Include="First" Version="1"><Version>2</Version></PackageReference></ItemGroup></Project>""", NuGetAnalysisStatus.Invalid)]
    [InlineData("""<Project><ItemGroup><PackageReference Include="First"><Version Condition="true">1</Version></PackageReference></ItemGroup></Project>""", NuGetAnalysisStatus.Unsupported)]
    [InlineData("""<Project><Target Name="Dynamic"><ItemGroup><PackageReference Include="First" Version="1" /></ItemGroup></Target></Project>""", NuGetAnalysisStatus.Unsupported)]
    [InlineData("""<Project><Import Project="other.props" /></Project>""", NuGetAnalysisStatus.Unsupported)]
    public void RejectsMalformedOrUnevaluableDeclarations(string xml, NuGetAnalysisStatus expected)
    {
        Write("Directory.Packages.props", "<Project />");
        var project = Write("App.csproj", xml);
        AssertFailure(expected, project);
    }

    [Theory]
    [InlineData("""<PackageVersion Include="First" Version="1" /><PackageVersion Include="FIRST" Version="2" />""", NuGetAnalysisStatus.Ambiguous)]
    [InlineData("""<PackageVersion Include="First" Version="1" Condition="'$(Configuration)'=='Debug'" />""", NuGetAnalysisStatus.Unsupported)]
    [InlineData("""<PackageVersion Include="Other" Version="1" />""", NuGetAnalysisStatus.Unsupported)]
    [InlineData("""<PackageVersion Include="First" Version="1" /><PackageVersion Update="First" Version="2" />""", NuGetAnalysisStatus.Unsupported)]
    public void RejectsUnresolvedOrAmbiguousCentralDeclarations(string items, NuGetAnalysisStatus expected)
    {
        Write("Directory.Packages.props", $"<Project><ItemGroup>{items}</ItemGroup></Project>");
        WriteProject("""<ItemGroup><PackageReference Include="First" /></ItemGroup>""", "true");
        AssertFailure(expected, directory);
    }

    [Fact]
    public void RejectsDisabledVersionOverrides()
    {
        WriteProject("""
            <PropertyGroup><CentralPackageVersionOverrideEnabled>false</CentralPackageVersionOverrideEnabled></PropertyGroup>
            <ItemGroup><PackageReference Include="First" VersionOverride="1" /></ItemGroup>
            """, "true");
        AssertFailure(NuGetAnalysisStatus.Unsupported, directory);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""" VersionOverride="2.0" """)]
    public void RejectsReferenceVersionsWhenCentralManagementIsEnabled(string extraMetadata)
    {
        WriteProject($"""<ItemGroup><PackageReference Include="First" Version="1.0" {extraMetadata} /></ItemGroup>""", "true");
        AssertFailure(NuGetAnalysisStatus.Invalid, directory);
    }

    [Theory]
    [InlineData("packages.lock.json", "{")]
    [InlineData("packages.lock.json", """{"version":"1","dependencies":{}}""")]
    [InlineData("packages.lock.json", """{"version":1,"version":1,"dependencies":{}}""")]
    [InlineData("packages.lock.json", """{"version":1,"dependencies":{"net10.0":{"First":{"type":"Direct"}}}}""")]
    [InlineData("packages.lock.json", """{"version":1,"dependencies":{"net10.0":{"First":{"type":"Direct","resolved":"$(Version)"}}}}""")]
    [InlineData("packages.lock.json", """{"version":1,"dependencies":{"net10.0":{"First":{"type":"Direct","resolved":"1.0"},"FIRST":{"type":"Direct","resolved":"2.0"}}}}""")]
    [InlineData("packages.lock.json", """{"version":1,"dependencies":[]}""")]
    [InlineData("obj/project.assets.json", """{"version":3,"libraries":{},"targets":{"net10.0":{"First":{"type":"package"}}}}""")]
    [InlineData("obj/project.assets.json", """{"version":3,"libraries":{},"targets":{},"project":{"restore":{"projectPath":"other.csproj"}}}""")]
    public void InvalidOptionalResolutionFilesDoNotReturnPartialSuccess(string file, string json)
    {
        WriteProject("""<ItemGroup><PackageReference Include="First" Version="1" /></ItemGroup>""");
        Write(file, json);
        AssertFailure(NuGetAnalysisStatus.Invalid, directory);
    }

    [Fact]
    public void BoundsDocumentSizeDepthAndDiscovery()
    {
        var project = WriteProject(new string(' ', 1_048_576));
        AssertFailure(NuGetAnalysisStatus.Invalid, project);
        WriteProject(string.Concat(Enumerable.Repeat("<Nested>", 65)) + string.Concat(Enumerable.Repeat("</Nested>", 65)));
        AssertFailure(NuGetAnalysisStatus.Invalid, project);
        WriteProject("");
        var cache = Write("packages.lock.json", new string(' ', 8_388_609));
        AssertFailure(NuGetAnalysisStatus.Invalid, project);
        File.WriteAllText(cache, "{\"data\":" + new string('[', 65) + "0" + new string(']', 65) + "}");
        AssertFailure(NuGetAnalysisStatus.Invalid, project);
        File.Delete(cache);
        for (var index = 0; index < 257; index++)
        {
            Write($"entry-{index}", "");
        }

        AssertFailure(NuGetAnalysisStatus.Invalid, directory);
    }

    [Fact]
    public void RejectsLinksForProjectCentralFileAssetsAndAncestors()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var project = WriteProject("");
        var link = Path.Combine(directory, "Link.csproj");
        File.CreateSymbolicLink(link, project);
        AssertFailure(NuGetAnalysisStatus.Unavailable, link);
        File.Delete(link);
        var central = Path.Combine(directory, "Directory.Packages.props");
        File.CreateSymbolicLink(central, project);
        AssertFailure(NuGetAnalysisStatus.Unavailable, project);
        File.Delete(central);
        var obj = Path.Combine(directory, "obj");
        Directory.CreateSymbolicLink(obj, directory);
        AssertFailure(NuGetAnalysisStatus.Unavailable, project);
        Directory.Delete(obj);
        var alias = Path.Combine(directory, "alias");
        Directory.CreateSymbolicLink(alias, directory);
        AssertFailure(NuGetAnalysisStatus.Unavailable, Path.Combine(alias, "App.csproj"));
        Directory.Delete(alias);
    }

    [Fact]
    public void NeverChangesProjectOrCacheBytes()
    {
        WriteProject("""<ItemGroup><PackageReference Include="First" Version="1" /></ItemGroup>""");
        Write("packages.lock.json", """{"version":2,"dependencies":{"net10.0":{"First":{"type":"Direct","resolved":"1.0.0"}}}}""");
        var before = Directory.GetFiles(directory).ToDictionary(path => path, path => SHA256.HashData(File.ReadAllBytes(path)));
        Assert.Equal(NuGetAnalysisStatus.Success, LocalNuGetDependencyAnalyzer.Analyze(directory).Status);
        Assert.Equal(before.Keys.Order(), Directory.GetFiles(directory).Order());
        foreach (var (path, hash) in before)
        {
            Assert.Equal(hash, SHA256.HashData(File.ReadAllBytes(path)));
        }
    }

    private string WriteProject(string body, string central = "false") =>
        Write("App.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
            <PropertyGroup><ManagePackageVersionsCentrally>{central}</ManagePackageVersionsCentrally></PropertyGroup>
            {body}
            </Project>
            """);

    private string Write(string relative, string content)
    {
        var path = Path.Combine(directory, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static void AssertFailure(NuGetAnalysisStatus status, string path)
    {
        var result = LocalNuGetDependencyAnalyzer.Analyze(path);
        Assert.Equal(status, result.Status);
        Assert.Null(result.ProjectFile);
        Assert.Empty(result.Dependencies);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
