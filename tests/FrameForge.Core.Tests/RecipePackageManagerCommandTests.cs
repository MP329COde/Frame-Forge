using FrameForge.Core;
using Xunit;

namespace FrameForge.Core.Tests;

public sealed class RecipePackageManagerCommandTests
{
    [Fact]
    public void DotnetCommandAddsThePackageWithoutRestoring()
    {
        var command = RecipePackageManagerCommandBuilder.Build(
            new AddPackageReferenceRecipeStep(RecipePackageManager.Dotnet, "Example.Package", "1.2.3"),
            "DemoApi");

        Assert.Equal("dotnet", command.Executable);
        Assert.Equal(
            [
                "add",
                "package",
                "Example.Package",
                "--version",
                "1.2.3",
                "--no-restore",
                "--project",
                "DemoApi.csproj"
            ],
            command.Arguments);
    }

    [Fact]
    public void NpmCommandUpdatesTheLockWithoutScriptsOrAudit()
    {
        var command = RecipePackageManagerCommandBuilder.Build(
            new AddPackageReferenceRecipeStep(RecipePackageManager.Npm, "example-package", "1.2.3"),
            "DemoWeb");

        Assert.Equal("npm", command.Executable);
        Assert.Equal(
            [
                "install",
                "--prefix",
                ".",
                "--workspaces=false",
                "--package-lock-only",
                "--save-exact",
                "--ignore-scripts",
                "--no-audit",
                "--no-fund",
                "example-package@1.2.3"
            ],
            command.Arguments);
    }
}
