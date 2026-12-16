using System.Security.Cryptography;
using System.Text;
using FrameForge.Cli;
using FrameForge.Infrastructure;
using System.CommandLine;

namespace FrameForge.Cli.Tests;

public sealed class ToolCommandsTests
{
    [Fact]
    public async Task AddDryRunShowsExactVectorAndNeverExecutes()
    {
        var executor = new FakeRunner();
        var command = CreateCommand(executor);

        var result = await InvokeAsync(command, ["add", "fnm", "22.11.0", "--dry-run"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("fnm install 22.11.0", result.Output, StringComparison.Ordinal);
        Assert.Contains("Aucune commande exécutée", result.Output, StringComparison.Ordinal);
        Assert.Empty(executor.Commands);
    }

    [Fact]
    public async Task NetworkAndExplicitConfirmationAreBothRequiredBeforeInstallation()
    {
        var executor = new FakeRunner();
        var confirmationCalls = 0;
        var command = ToolCommands.Create(
            doctor: new LocalEnvironmentDoctor(new FakeRunner()),
            runtimeManager: new LocalRuntimeManager(new FakeRunner(), executor),
            confirmer: _ =>
            {
                confirmationCalls++;
                return false;
            });

        var withoutNetwork = await InvokeAsync(command, ["add", "fnm", "22.11.0", "--yes"]);
        Assert.Equal(2, withoutNetwork.ExitCode);
        Assert.Empty(executor.Commands);
        Assert.Equal(0, confirmationCalls);

        var declined = await InvokeAsync(command, ["add", "fnm", "22.11.0", "--allow-network"]);
        Assert.Equal(2, declined.ExitCode);
        Assert.Empty(executor.Commands);
        Assert.Equal(1, confirmationCalls);

        var confirmed = await InvokeAsync(command, ["add", "fnm", "22.11.0", "--allow-network", "--yes"]);
        Assert.Equal(0, confirmed.ExitCode);
        Assert.Equal("fnm install 22.11.0", Assert.Single(executor.Commands));
    }

    [Fact]
    public async Task ListReadsTheRealDiagnosticInventory()
    {
        var inspector = new FakeRunner();
        var command = ToolCommands.Create(doctor: new LocalEnvironmentDoctor(inspector));

        var result = await InvokeAsync(command, ["list", "--json"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("\"name\": \"fnm\"", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("uv python list --only-installed --no-python-downloads", inspector.Commands);
        Assert.Contains("rustup toolchain list", inspector.Commands);
    }

    [Fact]
    public async Task RustupUpdateUsesTheExactNoSelfUpdateCommand()
    {
        var executor = new FakeRunner();
        var command = CreateCommand(executor);

        var result = await InvokeAsync(
            command,
            ["update", "rustup", "1.85.0-aarch64-apple-darwin", "--allow-network", "--yes"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(
            "rustup toolchain install 1.85.0-aarch64-apple-darwin --no-self-update",
            Assert.Single(executor.Commands));
    }

    [Fact]
    public async Task UseRequiresExplicitProjectAndDryRunDoesNotWrite()
    {
        var project = CreateProjectDirectory();
        try
        {
            var command = ToolCommands.Create();
            var noProject = await InvokeAsync(command, ["use", "fnm", "22.11.0", "--yes"]);
            Assert.Equal(2, noProject.ExitCode);

            var dryRun = await InvokeAsync(command, ["use", "fnm", "22.11.0", "--project", project, "--dry-run"]);
            Assert.Equal(0, dryRun.ExitCode);
            Assert.Contains(".nvmrc", dryRun.Output, StringComparison.Ordinal);
            Assert.Contains("Aucun PATH", dryRun.Output, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(project, ".nvmrc")));
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Fact]
    public async Task UseRefusesExistingPinWithoutExpectedFingerprint()
    {
        var project = CreateProjectDirectory();
        try
        {
            var path = Path.Combine(project, ".nvmrc");
            await File.WriteAllTextAsync(path, "20.1.0" + Environment.NewLine);
            var command = ToolCommands.Create();

            var result = await InvokeAsync(command, ["use", "fnm", "22.11.0", "--project", project, "--yes"]);

            Assert.Equal(2, result.ExitCode);
            Assert.Contains("--expected-sha256", result.Output, StringComparison.Ordinal);
            Assert.Equal("20.1.0" + Environment.NewLine, await File.ReadAllTextAsync(path));
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Fact]
    public async Task UseDryRunDisplaysExistingFingerprintWithoutRequiringItAsInput()
    {
        var project = CreateProjectDirectory();
        try
        {
            var path = Path.Combine(project, ".nvmrc");
            var original = "20.1.0" + Environment.NewLine;
            await File.WriteAllTextAsync(path, original);
            var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(original)));
            var command = ToolCommands.Create();

            var result = await InvokeAsync(
                command,
                ["use", "fnm", "22.11.0", "--project", project, "--dry-run"]);

            Assert.Equal(0, result.ExitCode);
            Assert.Contains(expected, result.Output, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Aucun fichier écrit", result.Output, StringComparison.Ordinal);
            Assert.Equal(original, await File.ReadAllTextAsync(path));
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    [Fact]
    public async Task UnsupportedManagersAreClearlyRejectedWithoutAttemptingInstallation()
    {
        var executor = new FakeRunner();
        var command = CreateCommand(executor);

        var result = await InvokeAsync(command, ["add", "npm", "10.0.0", "--allow-network", "--yes"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("Gestionnaire non pris en charge", result.Output, StringComparison.Ordinal);
        Assert.Empty(executor.Commands);
    }

    private static Command CreateCommand(FakeRunner executor) =>
        ToolCommands.Create(
            doctor: new LocalEnvironmentDoctor(new FakeRunner()),
            runtimeManager: new LocalRuntimeManager(new FakeRunner(), executor));

    private static string CreateProjectDirectory()
    {
        var project = Path.Combine(
            Directory.GetCurrentDirectory(),
            $"cli-tool-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        return project;
    }

    private static async Task<CommandResult> InvokeAsync(Command command, string[] arguments)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var exitCode = await command.Parse(arguments).InvokeAsync();
            return new CommandResult(exitCode, output.ToString() + error.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    private sealed record CommandResult(int ExitCode, string Output);

    private sealed class FakeRunner : ILocalDiagnosticCommandRunner
    {
        public List<string> Commands { get; } = [];

        public Task<DiagnosticCommandResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var command = $"{executable} {string.Join(" ", arguments)}";
            Commands.Add(command);
            var output = command switch
            {
                "dotnet --list-sdks" => "10.0.100 [/sdk]",
                "dotnet new list avalonia" => "avalonia.app",
                "node --version" => "v22.11.0",
                "npm --version" => "10.9.0",
                "python3 --version" => "Python 3.13.2",
                "git --version" => "git version 2.45.0",
                "docker --version" => "Docker version 27.0.0",
                "podman --version" => "podman version 5.0.0",
                "fnm --version" => "fnm 1.38.1",
                "fnm list" => "* v22.11.0",
                "uv --version" => "uv 0.5.0",
                "uv python list --only-installed --no-python-downloads" => "cpython-3.13.2-macos-aarch64-none",
                "rustup --version" => "rustup 1.27.1",
                "rustup toolchain list" => "stable-aarch64-apple-darwin (active, default)",
                _ => "commande réussie"
            };
            return Task.FromResult(new DiagnosticCommandResult(true, 0, output, "", ""));
        }
    }
}
