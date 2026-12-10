using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class RecipeOptionsTests
{
    [Fact]
    public void PlansOnlyDeclaredSelectedOperations()
    {
        var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
        var defaults = ProjectGenerationPlanner.CreatePlan(recipe, "Demo", ".");
        Assert.Equal("minimal", defaults.Options.Architecture);
        Assert.DoesNotContain(defaults.Commands, command => command.Executable == "git");
        Assert.DoesNotContain(defaults.Files, file => file.Path == "LICENSE");

        var selected = ProjectGenerationPlanner.CreatePlan(recipe, "Demo", ".", options:
            new ProjectGenerationOptions(true, "controllers", "MIT", "Jane Doe", "2026"));
        Assert.Contains("--use-controllers", selected.Arguments);
        Assert.Contains(selected.Files, file => file.Path.Replace('\\', '/') == "Controllers/WeatherForecastController.cs");
        Assert.Contains(selected.Files, file => file.Path == "LICENSE" && file.Content!.Contains("Copyright (c) 2026 Jane Doe", StringComparison.Ordinal));
        var license = Assert.Single(selected.Files, file => file.Path == "LICENSE").Content;
        Assert.Equal("""
            MIT License

            Copyright (c) 2026 Jane Doe

            Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

            The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

            THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

            """, license);
        Assert.Contains(selected.Commands, command => command.Executable == "git"
            && command.Arguments.SequenceEqual(["init", "--template="]));
        Assert.Contains(selected.Tools, tool => tool.Tool == RecipeTool.Git);
        Assert.Equal(selected.Options, selected.WithToolChecks(new Dictionary<RecipeTool, RecipeToolCheckResult>()).Options);
    }

    [Fact]
    public void RejectsUnknownAndIncompleteOptionsBeforePlanning()
    {
        var api = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
        var desktop = RecipeCatalog.LoadEmbedded().FindById("avalonia")!;
        Assert.Throws<ArgumentException>(() => ProjectGenerationPlanner.CreatePlan(desktop, "Demo", ".", options: new(Architecture: "controllers")));
        Assert.Throws<ArgumentException>(() => ProjectGenerationPlanner.CreatePlan(api, "Demo", ".", options: new(License: "GPL")));
        Assert.Throws<ArgumentException>(() => ProjectGenerationPlanner.CreatePlan(api, "Demo", ".", options: new(License: "MIT")));
        Assert.Throws<ArgumentException>(() => ProjectGenerationPlanner.CreatePlan(api, "Demo", ".", options: new(CopyrightHolder: "Jane")));
        Assert.Throws<ArgumentException>(() => ProjectGenerationPlanner.CreatePlan(api, "Demo", ".", options: new(License: "MIT", CopyrightHolder: "Jane\nDoe", CopyrightYear: "2026")));
        Assert.Throws<ArgumentException>(() => ProjectGenerationPlanner.CreatePlan(api with { Options = null }, "Demo", ".", options: new(InitializeGit: true)));
        var deniedLegacy = api with
        {
            RequiredTools = api.RequiredTools.Append(new RecipeToolRequirement(RecipeTool.Git, [])).ToArray(),
            Steps = api.Steps.Append(new InitializeGitRecipeStep()).ToArray(),
            Options = new RecipeOptions(false, [], [])
        };
        Assert.False(ProjectGenerationPlanner.AllowsOptionalGit(deniedLegacy));
        Assert.Throws<ArgumentException>(() =>
            ProjectGenerationPlanner.CreatePlan(deniedLegacy, "Demo", ".", options: new(InitializeGit: true)));
        var defaultPlan = ProjectGenerationPlanner.CreatePlan(deniedLegacy, "Demo", ".");
        Assert.DoesNotContain(defaultPlan.Commands, command => command.Executable == "git");
        Assert.DoesNotContain(defaultPlan.Tools, tool => tool.Tool == RecipeTool.Git);
        var executableLegacy = deniedLegacy with
        {
            Steps = deniedLegacy.Steps.Append(new RunExecutableRecipeStep(RecipeTool.Git, ["status"], 1, false)).ToArray()
        };
        var blockedPlan = ProjectGenerationPlanner.CreatePlan(executableLegacy, "Demo", ".");
        Assert.Contains(blockedPlan.Tools, tool => tool.Tool == RecipeTool.Git);
        Assert.True(blockedPlan.HasUnimplementedRecipeSteps);
    }

    [Fact]
    public void LoaderRejectsUndeclaredAndIncompatibleOptionDefinitions()
    {
        var recipe = RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!;
        var json = Encoding.UTF8.GetString(RecipeLoader.Serialize(recipe));
        using var incomplete = new MemoryStream(Encoding.UTF8.GetBytes(json.Replace("\"allowInitializeGit\":true,", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => RecipeLoader.Load(incomplete));
        Assert.Throws<JsonException>(() => RecipeLoader.Serialize(recipe with
        {
            Options = new RecipeOptions(true, ["minimal", "unknown"], ["MIT"])
        }));
        Assert.Throws<JsonException>(() => RecipeLoader.Serialize(recipe with
        {
            Options = new RecipeOptions(true, ["minimal", "controllers"], ["MIT", "MIT"])
        }));
    }
}
