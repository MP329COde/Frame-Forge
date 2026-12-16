using System.Collections.Concurrent;
using System.CommandLine;
using System.Net;
using System.Text;
using System.Text.Json;
using FrameForge.Cli;
using FrameForge.Infrastructure;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace FrameForge.Cli.Tests;

public sealed class DependencyCommandsTests : IDisposable
{
    private readonly string project = Path.Combine(Environment.CurrentDirectory, $"dependency-cli-{Guid.NewGuid():N}");
    private readonly StubHandler handler = new();
    private readonly PackageRegistryClient registry;
    private readonly DependencyUpdateService service;

    public DependencyCommandsTests()
    {
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, "package.json"),
            """{"dependencies":{"alpha":"^1.0.0"}}""" + "\n");
        File.WriteAllText(Path.Combine(project, "package-lock.json"),
            """{"lockfileVersion":3,"packages":{"":{"name":"root"},"node_modules/alpha":{"version":"1.0.0"}}}""");
        registry = new PackageRegistryClient(handler);
        service = new DependencyUpdateService(registry);
    }

    [Fact]
    public async Task CheckRequiresExplicitProjectAndNoConsentMeansNoRequests()
    {
        var command = DependencyCommands.Create(service);
        Assert.Equal("deps", command.Name);
        Assert.Contains("dependencies", command.Aliases);
        var missing = await InvokeAsync(command, ["check", "--json"]);
        Assert.Equal(2, missing.ExitCode);
        var networkPath = await InvokeAsync(command, ["check", "--project", "//invalid-host/project"]);
        Assert.Equal(2, networkPath.ExitCode);

        var inventory = await InvokeAsync(command, ["check", "--project", project, "--json"]);
        Assert.Equal(0, inventory.ExitCode);
        using var document = JsonDocument.Parse(inventory.Output);
        Assert.Equal("alpha", document.RootElement.GetProperty("packages")[0].GetProperty("name").GetString());
        Assert.Empty(handler.Requests);

        var selected = await InvokeAsync(command,
            ["check", "--project", project, "--package", "alpha", "--ecosystem", "npm", "--json"]);
        Assert.Equal(0, selected.ExitCode);
        Assert.Contains("consentement", selected.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task NetworkCheckRequiresSingleExplicitPackageAndConsent()
    {
        File.Delete(Path.Combine(project, "package-lock.json"));
        var command = DependencyCommands.Create(service);
        var unspecified = await InvokeAsync(command, ["check", "--project", project, "--allow-network"]);
        Assert.Equal(2, unspecified.ExitCode);
        Assert.Empty(handler.Requests);

        var checkedPackage = await InvokeAsync(command,
            ["check", "--project", project, "--package", "alpha", "--ecosystem", "npm", "--allow-network", "--json"]);

        Assert.Equal(0, checkedPackage.ExitCode);
        Assert.Contains("\"status\": \"Unverified\"", checkedPackage.Output, StringComparison.Ordinal);
        Assert.Single(handler.Requests);
        Assert.Equal("registry.npmjs.org", Assert.Single(handler.Requests).Host);
    }

    [Fact]
    public async Task CheckQueriesOsvOnlyForLocallyResolvedVersionAndReturnsItsAdvisory()
    {
        File.WriteAllText(Path.Combine(project, "package-lock.json"),
            """{"lockfileVersion":3,"packages":{"":{"name":"root"},"node_modules/alpha":{"version":"1.0.0"}}}""");
        var command = DependencyCommands.Create(service);

        var result = await InvokeAsync(command,
            ["check", "--project", project, "--package", "alpha", "--ecosystem", "npm", "--allow-network", "--json"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("GHSA-1234-5678-abcd", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"recommendedVersion\": \"1.4.0\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"higherMajorVersion\": \"2.0.0\"", result.Output, StringComparison.Ordinal);
        using var payload = JsonDocument.Parse(result.Output);
        var message = payload.RootElement.GetProperty("check").GetProperty("update").GetProperty("message").GetString();
        Assert.Contains("majeure supérieure", message, StringComparison.Ordinal);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains(handler.Requests, uri => uri.Host == "api.osv.dev");
    }

    [Fact]
    public async Task DryRunRequiresFingerprintAndConfirmationBeforeOnlyManifestChanges()
    {
        var command = DependencyCommands.Create(service, _ => false);
        var arguments = new[] { "update", "--project", project, "--package", "alpha", "--ecosystem", "npm", "--version", "1.4.0" };
        var dryRun = await InvokeAsync(command, [.. arguments, "--dry-run", "--json"]);
        Assert.Equal(0, dryRun.ExitCode);
        using var json = JsonDocument.Parse(dryRun.Output);
        var hash = json.RootElement.GetProperty("expectedFingerprint").GetString()!;
        Assert.Contains("^1.4.0", json.RootElement.GetProperty("diff").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, json.RootElement.GetProperty("commands").GetArrayLength());
        Assert.Contains("^1.0.0", File.ReadAllText(Manifest), StringComparison.Ordinal);

        var noHash = await InvokeAsync(command, [.. arguments, "--yes"]);
        Assert.Equal(2, noHash.ExitCode);
        var noConfirmation = await InvokeAsync(command, [.. arguments, "--expected-sha256", hash]);
        Assert.Equal(2, noConfirmation.ExitCode);
        Assert.Contains("^1.0.0", File.ReadAllText(Manifest), StringComparison.Ordinal);

        var applied = await InvokeAsync(command, [.. arguments, "--expected-sha256", hash, "--yes"]);
        Assert.Equal(0, applied.ExitCode);
        Assert.Contains("^1.4.0", File.ReadAllText(Manifest), StringComparison.Ordinal);
        Assert.Contains("aucune restauration ni installation", applied.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ChangedManifestAndMajorVersionAreRejected()
    {
        var command = DependencyCommands.Create(service);
        var arguments = new[] { "update", "--project", project, "--package", "alpha", "--ecosystem", "npm", "--version", "1.4.0" };
        var dryRun = await InvokeAsync(command, [.. arguments, "--dry-run", "--json"]);
        using var json = JsonDocument.Parse(dryRun.Output);
        var hash = json.RootElement.GetProperty("expectedFingerprint").GetString()!;
        File.AppendAllText(Manifest, " ");
        var result = await InvokeAsync(command, [.. arguments, "--expected-sha256", hash, "--yes"]);
        Assert.Equal(2, result.ExitCode);
        Assert.Contains("^1.0.0", File.ReadAllText(Manifest), StringComparison.Ordinal);
        var major = await InvokeAsync(command, ["update", "--project", project, "--package", "alpha", "--ecosystem", "npm",
            "--version", "2.0.0", "--dry-run"]);
        Assert.Equal(2, major.ExitCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AmbiguousPackageIsNeverQueriedOrUpdated()
    {
        File.WriteAllText(Manifest, """{"dependencies":{"alpha":"1.0.0"},"devDependencies":{"alpha":"1.0.0"}}""");
        var command = DependencyCommands.Create(service);

        var result = await InvokeAsync(command,
            ["check", "--project", project, "--package", "alpha", "--ecosystem", "npm", "--allow-network"]);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("ambigu", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(handler.Requests);
    }

    private string Manifest => Path.Combine(project, "package.json");

    public void Dispose()
    {
        registry.Dispose();
        Directory.Delete(project, recursive: true);
    }

    private static async Task<(int ExitCode, string Output)> InvokeAsync(Command command, string[] arguments)
    {
        var oldOut = Console.Out;
        var oldError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var exitCode = await command.Parse(arguments).InvokeAsync();
            return (exitCode, output.ToString() + error.ToString());
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldError);
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public ConcurrentQueue<Uri> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.Host == "api.osv.dev"
                        ? """{"vulns":[{"id":"GHSA-1234-5678-abcd","summary":"Avis de test"}]}"""
                        : """{"versions":{"1.0.0":{},"1.4.0":{},"2.0.0":{}}}""",
                    Encoding.UTF8, "application/json")
            });
        }
    }
}
