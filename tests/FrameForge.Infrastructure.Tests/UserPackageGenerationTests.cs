using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class UserPackageGenerationTests
{
    [UnixOnlyFact]
    public void CommandAllowlistAcceptsValidatedUserPackagesAndRejectsExoticOnes()
    {
        var dev = RecipePackageManagerCommandBuilder.Build(
            new AddPackageReferenceRecipeStep(RecipePackageManager.Npm, "@storybook/react-vite", "11.0.6"), "App", true);
        Assert.Equal("npm", ProcessCommandResolver.Resolve(dev.Executable, dev.Arguments).Executable);
        var nuget = RecipePackageManagerCommandBuilder.Build(
            new AddPackageReferenceRecipeStep(RecipePackageManager.Dotnet, "Humanizer.Core", "2.14.1"), "App");
        Assert.Equal("dotnet", ProcessCommandResolver.Resolve(nuget.Executable, nuget.Arguments).Executable);

        foreach (var reference in new[] { "left-pad@file:../x", "left-pad@^1.0.0", "git+https://x/y.git@1.0.0", "left-pad@latest" })
        {
            string[] arguments = ["install", "--prefix", ".", "--workspaces=false", "--package-lock-only",
                "--save-exact", "--ignore-scripts", "--no-audit", "--no-fund", reference];
            Assert.Throws<ArgumentException>(() => ProcessCommandResolver.Resolve("npm", arguments));
        }

        string[] withoutIgnoreScripts = ["install", "--prefix", ".", "--workspaces=false", "--package-lock-only",
            "--save-exact", "--save-dev", "--no-audit", "--no-fund", "left-pad@1.3.0"];
        Assert.Throws<ArgumentException>(() => ProcessCommandResolver.Resolve("npm", withoutIgnoreScripts));
    }

    [Fact]
    public async Task ResolverReturnsHighestStableVersionFromOfficialRegistryOnly()
    {
        var requested = new List<Uri>();
        var handler = new StubHandler(request =>
        {
            requested.Add(request.RequestUri!);
            var body = request.RequestUri!.Host == "registry.npmjs.org"
                ? """{"versions":{"1.9.0":{},"1.10.0":{},"2.0.0-beta.1":{}}}"""
                : "{}";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
                RequestMessage = request
            };
        });
        using var client = new PackageRegistryClient(handler);
        var resolver = new UserPackageVersionResolver(client);

        Assert.Equal("1.10.0", await resolver.ResolveLatestStableAsync(PackageEcosystem.Npm, "left-pad"));
        Assert.All(requested, uri => Assert.Contains(uri.Host, new[] { "registry.npmjs.org", "api.osv.dev" }));
        await Assert.ThrowsAsync<ArgumentException>(() => resolver.ResolveLatestStableAsync(PackageEcosystem.Npm, "file:../x"));
        await Assert.ThrowsAsync<ArgumentException>(() => resolver.ResolveLatestStableAsync(PackageEcosystem.Cargo, "serde"));
    }

    [Fact]
    public async Task ResolverFailsClearlyWhenRegistryIsUnavailable()
    {
        using var client = new PackageRegistryClient(new StubHandler(request =>
            new HttpResponseMessage(HttpStatusCode.InternalServerError) { RequestMessage = request }));
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new UserPackageVersionResolver(client).ResolveLatestStableAsync(PackageEcosystem.NuGet, "Humanizer.Core"));
        Assert.Contains("version", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AspNetCoreProjectWithChosenNuGetPackageIsGeneratedAndCompiles()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"user-package-nuget-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!, "PackageApi", root,
                options: new ProjectGenerationOptions(Packages: [new UserPackageRequest("Humanizer.Core", "2.14.1")]));
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json")).GenerateAsync(plan);

            var project = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "PackageApi.csproj"));
            Assert.Contains("Include=\"Humanizer.Core\"", project, StringComparison.Ordinal);
            Assert.Contains("Version=\"2.14.1\"", project, StringComparison.Ordinal);
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "frameforge.json")));
            Assert.Equal("Humanizer.Core",
                manifest.RootElement.GetProperty("options").GetProperty("packages")[0].GetProperty("id").GetString());
            await RunAsync("dotnet", result.ProjectPath, "build", "-warnaserror");
        }
        finally
        {
            TestCleanup.DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task PackageAlreadyDeclaredByTheGeneratorTemplateIsRefusedWithoutOverwriting()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"user-package-conflict-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                RecipeCatalog.LoadEmbedded().FindById("asp-net-core")!, "ConflictApi", root,
                options: new ProjectGenerationOptions(Packages: [new UserPackageRequest("Microsoft.AspNetCore.OpenApi", "10.0.0")]));
            var exception = await Assert.ThrowsAsync<ProjectGenerationException>(
                () => new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json")).GenerateAsync(plan));
            Assert.Contains("déjà déclaré", exception.Message, StringComparison.Ordinal);
            Assert.False(Directory.Exists(plan.TargetPath));
            Assert.Empty(Directory.EnumerateDirectories(root));
        }
        finally
        {
            TestCleanup.DeleteDirectory(root);
        }
    }

    /// <summary>
    /// Génération réelle (réseau requis : create-vite, registre npm) ; activée avec FRAMEFORGE_NPM_SMOKE=1.
    /// Vérifie package.json, le fichier de verrouillage, l'absence de node_modules, puis npm install et build-storybook.
    /// </summary>
    [Fact]
    public async Task ReactProjectWithChosenNpmPackagesAndStorybookModuleBuildsStorybook()
    {
        if (Environment.GetEnvironmentVariable("FRAMEFORGE_NPM_SMOKE") != "1")
        {
            return;
        }

        var root = Path.Combine(Directory.GetCurrentDirectory(), $"user-package-npm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                RecipeCatalog.LoadEmbedded().FindById("react")!, "NpmDemo", root,
                requestedModuleIds: ["storybook"],
                options: new ProjectGenerationOptions(Packages:
                [
                    new UserPackageRequest("left-pad", "1.3.0"),
                    new UserPackageRequest("prettier", "3.3.3", IsDevelopment: true)
                ]));
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"))
                .GenerateAsync(plan, allowNetwork: true);

            using var package = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "package.json")));
            Assert.Equal("1.3.0", package.RootElement.GetProperty("dependencies").GetProperty("left-pad").GetString());
            Assert.Equal("3.3.3", package.RootElement.GetProperty("devDependencies").GetProperty("prettier").GetString());
            Assert.Equal("11.0.6", package.RootElement.GetProperty("devDependencies").GetProperty("storybook").GetString());
            Assert.Contains("storybook", package.RootElement.GetProperty("scripts").GetProperty("build-storybook").GetString(), StringComparison.Ordinal);
            var lock_ = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "package-lock.json"));
            Assert.Contains("node_modules/left-pad", lock_, StringComparison.Ordinal);
            Assert.Contains("node_modules/prettier", lock_, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(result.ProjectPath, "node_modules")));

            await RunAsync("npm", result.ProjectPath, "ci", "--no-audit", "--no-fund");
            await RunAsync("npm", result.ProjectPath, "run", "build-storybook");
            await RunAsync("npm", result.ProjectPath, "run", "build");
        }
        finally
        {
            TestCleanup.DeleteDirectory(root);
        }
    }

    private static async Task RunAsync(string executable, string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"{await stdout}\n{await stderr}");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
