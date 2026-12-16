namespace FrameForge.Recipes.Tests;

public sealed class NpmLauncherTests
{
    [Fact]
    public void WindowsCommandPreservesSeparateArgumentsWithoutVersionProbe()
    {
        using var sandbox = new Sandbox();
        var nodeDirectory = Path.Combine(sandbox.Root, "node runtime");
        var npmDirectory = Path.Combine(sandbox.Root, "npm installation");
        var cli = Path.Combine(npmDirectory, "node_modules", "npm", "bin", "npm-cli.js");
        Directory.CreateDirectory(nodeDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(cli)!);
        var node = Path.Combine(nodeDirectory, "node.exe");
        File.WriteAllText(node, string.Empty);
        File.WriteAllText(cli, string.Empty);
        string[] arguments = ["run", "build", "--prefix", "path with spaces & symbols", "--workspaces=false", "--ignore-scripts"];

        var command = RecipeIntegrationTests.ResolveWindowsNpmCommand([nodeDirectory, npmDirectory], arguments);

        Assert.Equal(node, command.Executable);
        Assert.Equal([cli, .. arguments], command.Arguments);
    }

    [Fact]
    public void WindowsCommandFailsWhenNpmCliIsMissing()
    {
        using var sandbox = new Sandbox();
        File.WriteAllText(Path.Combine(sandbox.Root, "node.exe"), string.Empty);

        Assert.Throws<FileNotFoundException>(() =>
            RecipeIntegrationTests.ResolveWindowsNpmCommand([sandbox.Root], ["install", "--ignore-scripts"]));
    }
}
