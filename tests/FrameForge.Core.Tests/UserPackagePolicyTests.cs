using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class UserPackagePolicyTests
{
    [Theory]
    [InlineData("storybook")]
    [InlineData("@storybook/react-vite")]
    [InlineData("left-pad")]
    [InlineData("@scope/pkg.name_1~x")]
    public void AcceptsValidNpmNames(string name) =>
        Assert.Null(UserPackagePolicy.ValidateName(PackageEcosystem.Npm, name));

    [Theory]
    [InlineData("")]
    [InlineData("file:../local")]
    [InlineData("git+https://github.com/x/y.git")]
    [InlineData("http://example.com/p.tgz")]
    [InlineData("../evil")]
    [InlineData("./evil")]
    [InlineData("/abs/path")]
    [InlineData("C:\\dir")]
    [InlineData("Upper")]
    [InlineData("@scope/")]
    [InlineData("@/name")]
    [InlineData("a b")]
    [InlineData("pkg.tgz")]
    public void RejectsInvalidNpmNames(string name) =>
        Assert.NotNull(UserPackagePolicy.ValidateName(PackageEcosystem.Npm, name));

    [Theory]
    [InlineData("Humanizer.Core")]
    [InlineData("Newtonsoft.Json")]
    [InlineData("A")]
    public void AcceptsValidNuGetNames(string name) =>
        Assert.Null(UserPackagePolicy.ValidateName(PackageEcosystem.NuGet, name));

    [Theory]
    [InlineData("@scope/name")]
    [InlineData("Pkg.")]
    [InlineData("-Pkg")]
    [InlineData("https://nuget.org/x")]
    [InlineData("Pkg/Sub")]
    public void RejectsInvalidNuGetNames(string name) =>
        Assert.NotNull(UserPackagePolicy.ValidateName(PackageEcosystem.NuGet, name));

    [Theory]
    [InlineData(PackageEcosystem.Npm, "1.2.3")]
    [InlineData(PackageEcosystem.Npm, "11.0.6")]
    [InlineData(PackageEcosystem.Npm, "1.0.0-rc.1")]
    [InlineData(PackageEcosystem.NuGet, "2.14.1")]
    [InlineData(PackageEcosystem.NuGet, "1.0")]
    [InlineData(PackageEcosystem.NuGet, "1.2.3.4")]
    [InlineData(PackageEcosystem.NuGet, "9.0.0-preview.1")]
    public void AcceptsExactVersions(PackageEcosystem ecosystem, string version) =>
        Assert.Null(UserPackagePolicy.ValidateExactVersion(ecosystem, version));

    [Theory]
    [InlineData(PackageEcosystem.Npm, "")]
    [InlineData(PackageEcosystem.Npm, "latest")]
    [InlineData(PackageEcosystem.Npm, "^1.2.3")]
    [InlineData(PackageEcosystem.Npm, "~1.2.3")]
    [InlineData(PackageEcosystem.Npm, "1.x")]
    [InlineData(PackageEcosystem.Npm, "*")]
    [InlineData(PackageEcosystem.Npm, "1.2")]
    [InlineData(PackageEcosystem.Npm, "file:../x")]
    [InlineData(PackageEcosystem.Npm, "git+ssh://git@github.com/x/y.git")]
    [InlineData(PackageEcosystem.Npm, "http://x/y.tgz")]
    [InlineData(PackageEcosystem.Npm, "npm:other@1.0.0")]
    [InlineData(PackageEcosystem.Npm, "1.2.3+build")]
    [InlineData(PackageEcosystem.NuGet, "[1.0,2.0)")]
    [InlineData(PackageEcosystem.NuGet, "1.*")]
    [InlineData(PackageEcosystem.NuGet, "1")]
    [InlineData(PackageEcosystem.NuGet, "latest")]
    public void RejectsNonExactVersions(PackageEcosystem ecosystem, string version) =>
        Assert.NotNull(UserPackagePolicy.ValidateExactVersion(ecosystem, version));

    [Theory]
    [InlineData("storybook@11.0.6", PackageEcosystem.Npm, "storybook", "11.0.6")]
    [InlineData("@storybook/react-vite@11.0.6", PackageEcosystem.Npm, "@storybook/react-vite", "11.0.6")]
    [InlineData("@storybook/react-vite", PackageEcosystem.Npm, "@storybook/react-vite", null)]
    [InlineData("Humanizer.Core@2.14.1", PackageEcosystem.NuGet, "Humanizer.Core", "2.14.1")]
    [InlineData("Humanizer.Core", PackageEcosystem.NuGet, "Humanizer.Core", null)]
    public void ParsesReferences(string reference, PackageEcosystem ecosystem, string id, string? version) =>
        Assert.Equal((id, version), UserPackagePolicy.ParseReference(reference, ecosystem));

    [Theory]
    [InlineData("asp-net-core", true)]
    [InlineData("avalonia", true)]
    [InlineData("react", true)]
    [InlineData("nextjs", false)]
    [InlineData("fastapi", false)]
    [InlineData("tauri", false)]
    public void SupportsOnlyDotnetAndViteRecipes(string recipeId, bool supported)
    {
        var recipe = RecipeCatalog.LoadEmbedded().FindById(recipeId)!;
        Assert.Equal(supported, UserPackagePolicy.IsSupported(recipe));
    }

    [Fact]
    public void ValidateRejectsDuplicatesConflictsDevelopmentOnNuGetAndTooManyPackages()
    {
        var react = RecipeCatalog.LoadEmbedded().FindById("react")!;
        var nuget = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;

        var duplicate = Assert.Throws<ArgumentException>(() => UserPackagePolicy.Validate(react,
            [new("left-pad", "1.3.0"), new("left-pad", "1.3.0", true)], []));
        Assert.Contains("plusieurs fois", duplicate.Message, StringComparison.Ordinal);

        var conflict = Assert.Throws<ArgumentException>(() => UserPackagePolicy.Validate(react,
            [new("storybook", "11.0.6")], ["storybook"]));
        Assert.Contains("déjà imposé", conflict.Message, StringComparison.Ordinal);

        var development = Assert.Throws<ArgumentException>(() => UserPackagePolicy.Validate(nuget,
            [new("Humanizer.Core", "2.14.1", true)], []));
        Assert.Contains("npm", development.Message, StringComparison.Ordinal);

        var many = Enumerable.Range(0, UserPackagePolicy.MaximumPackages + 1)
            .Select(index => new UserPackageRequest($"pkg-{index}", "1.0.0")).ToArray();
        Assert.Throws<ArgumentException>(() => UserPackagePolicy.Validate(react, many, []));
        Assert.Equal(UserPackagePolicy.MaximumPackages, UserPackagePolicy.Validate(react, many[..UserPackagePolicy.MaximumPackages], []).Count);
    }
}
