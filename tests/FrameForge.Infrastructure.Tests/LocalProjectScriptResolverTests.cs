using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalProjectScriptResolverTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(),
        $"frameforge-project-scripts-{Guid.NewGuid():N}");

    public LocalProjectScriptResolverTests()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "Demo.csproj"), "<Project />");
    }

    [Theory]
    [InlineData("build", "build", "Demo.csproj", "--no-restore")]
    [InlineData("test", "test", "Demo.csproj", "--no-restore")]
    public void ResolveReturnsOnlyPredefinedDotnetCommands(
        string script,
        string firstArgument,
        string projectFile,
        string lastArgument)
    {
        var command = LocalProjectScriptResolver.Resolve(script, directory);

        Assert.Equal(Path.GetFullPath(directory), command.ProjectDirectory);
        Assert.Equal("dotnet", command.ProcessCommand.Executable);
        Assert.Equal([firstArgument, projectFile, lastArgument], command.ProcessCommand.Arguments);
    }

    [Fact]
    public void ResolveRunPassesProjectAndArgumentsSeparately()
    {
        var command = LocalProjectScriptResolver.Resolve("run", directory);

        Assert.Equal(["run", "--project", "Demo.csproj", "--no-restore"], command.ProcessCommand.Arguments);
    }

    [Theory]
    [InlineData("build", "node_modules/vite/bin/vite.js", "build")]
    [InlineData("run", "node_modules/vite/bin/vite.js")]
    public void ResolveViteTasksWithoutInvokingNpm(
        string script,
        params string[] expectedArguments)
    {
        File.Delete(Path.Combine(directory, "Demo.csproj"));
        File.WriteAllText(
            Path.Combine(directory, "package.json"),
            """{"name":"demo","devDependencies":{"vite":"9.4.0"}}""");

        var command = LocalProjectScriptResolver.Resolve(script, directory);

        Assert.Equal("node", command.ProcessCommand.Executable);
        Assert.Equal(expectedArguments, command.ProcessCommand.Arguments);
    }

    [Theory]
    [InlineData("npm run build")]
    [InlineData("build; touch marker")]
    [InlineData("../build")]
    [InlineData("publish")]
    public void ResolveRejectsArbitraryOrUnknownScripts(string script)
    {
        Assert.Throws<ArgumentException>(() => LocalProjectScriptResolver.Resolve(script, directory));
    }

    [Fact]
    public void ResolveRejectsAmbiguousProjectFiles()
    {
        File.WriteAllText(Path.Combine(directory, "Other.csproj"), "<Project />");

        Assert.Throws<InvalidDataException>(() => LocalProjectScriptResolver.Resolve("build", directory));
    }

    [Fact]
    public void CommandResolverRejectsProjectPathsAndOptionLikeFileNames()
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.ResolveProjectScript("build", "../Demo.csproj"));
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.ResolveProjectScript("build", "--help.csproj"));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
