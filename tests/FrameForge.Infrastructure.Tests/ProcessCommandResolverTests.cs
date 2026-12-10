using FrameForge.Core;
using FrameForge.Infrastructure;
using Xunit;

namespace FrameForge.Infrastructure.Tests;

public sealed class ProcessCommandResolverTests
{
    [Theory]
    [InlineData("dotnet")]
    [InlineData("node")]
    public void ResolvesInstalledRuntimeOutsideShellPath(string executable)
    {
        using var fixture = new RuntimeFixture();
        var installed = fixture.AddFile("installation with spaces", executable);
        var command = new ProcessCommand(executable, ["--version"]);

        var resolved = ProcessCommandResolver.ResolveMacRuntime(command, [], [Path.GetDirectoryName(installed)!]);

        Assert.Equal(installed, resolved.Executable);
        Assert.Equal(command.Arguments, resolved.Arguments);
    }

    [Theory]
    [InlineData("dotnet")]
    [InlineData("node")]
    [InlineData("npm")]
    public void PreservesRuntimeAlreadySelectedOnShellPath(string executable)
    {
        using var fixture = new RuntimeFixture();
        var selected = fixture.AddFile("selected", executable);
        fixture.AddFile("selected", "node");
        var fallback = fixture.AddFile("fallback", executable);
        var command = new ProcessCommand(executable, ["--version"]);

        var resolved = ProcessCommandResolver.ResolveMacRuntime(command,
            [Path.GetDirectoryName(selected)!], [Path.GetDirectoryName(fallback)!]);

        Assert.Same(command, resolved);
    }

    [Fact]
    public void LaunchesFallbackNpmThroughAbsoluteNodeWithoutDependingOnItsEnvShebang()
    {
        using var fixture = new RuntimeFixture();
        var node = fixture.AddFile("installation with spaces/bin", "node");
        var cli = fixture.AddFile("installation with spaces/lib/node_modules/npm/bin", "npm-cli.js");
        var command = new ProcessCommand("npm",
            ["exec", "--yes", "--package=create-vite@9.4.0", "--", "create-vite", ".", "--template", "react-ts"]);

        var resolved = ProcessCommandResolver.ResolveMacRuntime(command, [], [Path.GetDirectoryName(node)!]);

        Assert.Equal(Path.GetFullPath(node), resolved.Executable);
        Assert.Equal(new[] { Path.GetFullPath(cli) }.Concat(command.Arguments), resolved.Arguments);
    }

    [Fact]
    public void AllowsTheDeclaredDotnetGeneratorWithSeparatedPathArguments()
    {
        var arguments = new[]
        {
            "new",
            "webapi",
            "--name",
            "DemoApi",
            "--output",
            "/tmp/Frame Forge/DemoApi",
            "--framework",
            "net10.0",
            "--no-restore"
        };

        var command = ProcessCommandResolver.Resolve("dotnet", arguments);

        Assert.Equal("dotnet", command.Executable);
        Assert.Equal(arguments, command.Arguments);
    }

    [Fact]
    public void AllowsOnlyTheDeclaredAvaloniaTemplateInstallation()
    {
        var command = ProcessCommandResolver.Resolve(
            "dotnet",
            ["new", "install", "Avalonia.Templates"]);

        Assert.Equal(["new", "install", "Avalonia.Templates"], command.Arguments);
    }

    [Fact]
    public void RejectsInstallingUndeclaredDotnetTemplates()
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve("dotnet", ["new", "install", "Unknown.Templates"]));
    }

    [Fact]
    public void AllowsThePinnedReactGeneratorVector()
    {
        var command = ProcessCommandResolver.Resolve(
            "npm",
            [
                "exec",
                "--yes",
                "--package=create-vite@9.4.0",
                "--",
                "create-vite",
                ".",
                "--template",
                "react-ts"
            ]);

        var (executable, arguments) = NormalizeNpm(command);
        Assert.Equal("npm", executable);
        Assert.Equal(8, arguments.Count);
    }

    [Theory]
    [InlineData("store", "--label=FrameForge", "service", "com.frameforge.secrets", "account", "database-password")]
    [InlineData("lookup", "service", "com.frameforge.secrets", "account", "database-password")]
    [InlineData("clear", "service", "com.frameforge.secrets", "account", "database-password")]
    public void AllowsOnlyDeclaredSecretToolVectors(params string[] arguments)
    {
        var command = ProcessCommandResolver.Resolve("secret-tool", arguments);

        Assert.Equal("secret-tool", command.Executable);
        Assert.Equal(arguments, command.Arguments);
    }

    [Fact]
    public void RejectsUnrecognizedSecretToolOperations()
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve("secret-tool", ["lookup", "--all"]));
    }

    [Fact]
    public void AllowsOnlyReadOnlyGitBranchLookupForAProjectPath()
    {
        var projectPath = Path.Combine(Path.GetTempPath(), "Frame Forge");

        var command = ProcessCommandResolver.Resolve(
            "git",
            ["-C", projectPath, "branch", "--show-current"]);

        Assert.Equal("git", command.Executable);
        Assert.Equal(
            ["-C", projectPath, "branch", "--show-current"],
            command.Arguments);
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve("git", ["-C", projectPath, "reset", "--hard", "HEAD"]));
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve("git", ["-C", "relative/path", "branch", "--show-current"]));
    }

    [Theory]
    [InlineData("bash", "-c")]
    [InlineData("node", "-e")]
    [InlineData("dotnet", "exec")]
    [InlineData("git", "config")]
    [InlineData("npm", "run")]
    [InlineData("/usr/bin/dotnet", "--list-sdks")]
    public void RejectsUnlistedExecutablesAndCommandFamilies(string executable, string argument)
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve(executable, [argument]));
    }

    [Theory]
    [InlineData("python", "--version")]
    [InlineData("python3", "--version")]
    [InlineData("docker", "--version")]
    [InlineData("podman", "--version")]
    public void AllowsOnlyFixedVersionArgumentsForLocalToolDetection(string executable, string argument)
    {
        var command = ProcessCommandResolver.Resolve(executable, [argument]);

        Assert.Equal(executable, command.Executable);
        Assert.Equal([argument], command.Arguments);
    }

    [Theory]
    [InlineData("fnm", "--version")]
    [InlineData("fnm", "list")]
    [InlineData("fnm", "current")]
    [InlineData("uv", "--version")]
    [InlineData("uv", "python list --only-installed --no-python-downloads")]
    [InlineData("rustup", "--version")]
    [InlineData("rustup", "toolchain list")]
    public void AllowsOnlyReadOnlyVersionManagerInspectionCommands(string executable, string commandText)
    {
        var arguments = commandText.Split(' ');

        var command = ProcessCommandResolver.Resolve(executable, arguments);

        Assert.Equal(executable, command.Executable);
        Assert.Equal(arguments, command.Arguments);
    }

    [Theory]
    [InlineData("fnm", "install", "22")]
    [InlineData("fnm", "use", "22")]
    [InlineData("uv", "python", "install", "3.13")]
    [InlineData("uv", "self", "update")]
    [InlineData("rustup", "update")]
    [InlineData("rustup", "toolchain", "install", "stable")]
    [InlineData("rustup", "toolchain", "install", "1.85.0-aarch64-apple-darwin", "--no-self-update")]
    public void RejectsVersionManagerMutationCommands(string executable, params string[] arguments)
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve(executable, arguments));
    }

    [Theory]
    [InlineData("python", "-c")]
    [InlineData("python3", "script.py")]
    [InlineData("docker", "run")]
    [InlineData("docker", "pull")]
    [InlineData("podman", "run")]
    [InlineData("podman", "pull")]
    [InlineData("node", "-e")]
    [InlineData("/usr/bin/docker", "--version")]
    public void RejectsMutatedLocalToolCommandsAndExecutablePaths(string executable, string argument)
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve(executable, [argument]));
    }

    [Fact]
    public void RejectsArgumentsContainingControlCharacters()
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve("git", ["init\n--bare"]));
    }

    [Fact]
    public void RejectsExcessiveArgumentLists()
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve("git", Enumerable.Repeat("--version", 129).ToArray()));
    }

    [Fact]
    public void GenericCommandResolverDoesNotAuthorizeProjectScripts()
    {
        Assert.Throws<ArgumentException>(() =>
            ProcessCommandResolver.Resolve("dotnet", ["build", "Demo.csproj", "--no-restore"]));
    }

    [Theory]
    [InlineData(RecipePackageManager.Dotnet, "Example.Package", "1.2.3")]
    [InlineData(RecipePackageManager.Npm, "example-package", "1.2.3")]
    public void AllowsPackageCommandsBuiltFromValidatedRecipeSteps(
        RecipePackageManager manager,
        string packageId,
        string version)
    {
        var packageStep = new AddPackageReferenceRecipeStep(manager, packageId, version);
        var packageCommand = RecipePackageManagerCommandBuilder.Build(packageStep, "DemoProject");

        var command = ProcessCommandResolver.Resolve(
            packageCommand.Executable,
            packageCommand.Arguments);

        Assert.Equal(packageCommand.Arguments, NormalizeNpm(command).Arguments);
    }

    // Sous Windows, npm est lancé sans shell via node.exe et son npm-cli.js (BUG-01) :
    // le test compare alors la commande npm logique.
    private static (string Executable, IReadOnlyList<string> Arguments) NormalizeNpm(ProcessCommand command) =>
        command.Executable != "npm"
        && command.Arguments.Count > 0
        && command.Arguments[0].EndsWith("npm-cli.js", StringComparison.OrdinalIgnoreCase)
            ? ("npm", command.Arguments.Skip(1).ToArray())
            : (command.Executable, command.Arguments);

    private sealed class RuntimeFixture : IDisposable
    {
        private readonly string root = Path.Combine(AppContext.BaseDirectory, $"runtime-{Guid.NewGuid():N}");

        public string AddFile(string directory, string name)
        {
            var path = Path.Combine(root, directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!File.Exists(path))
            {
                using var file = new FileStream(path, FileMode.CreateNew);
            }
            return path;
        }

        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
