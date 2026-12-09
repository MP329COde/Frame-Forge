using System.Xml.Linq;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class GenerationIsolationTests
{
    [Fact]
    public async Task DotnetPackagesNeverModifyCentralVersionsOutsideTheGeneratedProject()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"generation-isolation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            const string parentPackages = """
                <Project>
                  <PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup>
                  <ItemGroup><PackageVersion Include="Microsoft.EntityFrameworkCore.Sqlite" Version="8.0.0" /></ItemGroup>
                </Project>
                """;
            var centralPath = Path.Combine(root, "Directory.Packages.props");
            await File.WriteAllTextAsync(centralPath, parentPackages);
            var parentTargetsPath = Path.Combine(root, "Directory.Build.targets");
            const string parentTargets = """
                <Project>
                  <Target Name="RejectInheritedTargets" BeforeTargets="CollectPackageReferences">
                    <Error Text="Les cibles parentes ne doivent pas être évaluées." />
                  </Target>
                </Project>
                """;
            await File.WriteAllTextAsync(parentTargetsPath, parentTargets);
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "IsolatedApi", root, ["sqlite"]);

            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json")).GenerateAsync(plan);

            Assert.Equal(parentPackages, await File.ReadAllTextAsync(centralPath));
            Assert.Equal(parentTargets, await File.ReadAllTextAsync(parentTargetsPath));
            var project = XDocument.Load(Path.Combine(result.ProjectPath, "IsolatedApi.csproj"));
            var reference = Assert.Single(project.Descendants("PackageReference"),
                element => element.Attribute("Include")?.Value == "Microsoft.EntityFrameworkCore.Sqlite");
            Assert.Equal(plan.Packages.Single(package => package.PackageId == "Microsoft.EntityFrameworkCore.Sqlite").Version,
                reference.Attribute("Version")?.Value);
            Assert.All(ProjectGenerationPlanner.DotnetIsolationFiles, file =>
            {
                Assert.Contains(plan.Files, planned => planned.Path == file.Path && planned.Content == file.Content);
                Assert.Equal(file.Content, File.ReadAllText(Path.Combine(result.ProjectPath, file.Path)));
            });
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("Directory.Packages.props")]
    [InlineData("Directory.Build.props")]
    [InlineData("Directory.Build.targets")]
    public void RecipeFilesCannotOverrideTheGenerationIsolation(string path)
    {
        var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
        recipe = recipe with { Steps = [new CreateFileRecipeStep(path, "<Project />")] };

        Assert.Throws<InvalidOperationException>(() => ProjectGenerationPlanner.CreatePlan(recipe, "Demo", "."));
    }
}
