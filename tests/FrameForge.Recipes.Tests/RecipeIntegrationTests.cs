using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;
using Xunit.Abstractions;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace FrameForge.Recipes.Tests;

public sealed class ExternalTheoryAttribute : TheoryAttribute
{
    public ExternalTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("FRAMEFORGE_RECIPES_FULL") != "1")
        {
            Skip = "Définir FRAMEFORGE_RECIPES_FULL=1 pour autoriser les téléchargements et compilations réels.";
        }
    }
}

public sealed class RecipeIntegrationTests(ITestOutputHelper output)
{
    [ExternalTheory]
    [InlineData("asp-net-core")]
    [InlineData("avalonia")]
    [InlineData("react")]
    [InlineData("fastapi")]
    [InlineData("nextjs")]
    [InlineData("tauri")]
    public async Task GeneratesBuildsAndExercisesRecipe(string recipe)
    {
        using var sandbox = new Sandbox();
        if (recipe == "avalonia")
        {
            await Run(sandbox.Root, "dotnet", "new", "install", "Avalonia.Templates@12.2.1");
        }

        var plan = ProjectGenerationPlanner.CreatePlan(recipe, "RecipeDemo", sandbox.Root);
        var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));
        var result = await generator.GenerateAsync(plan, allowNetwork: true);
        output.WriteLine(result.StandardOutput);
        output.WriteLine(result.StandardError);

        var actualFiles = Directory.EnumerateFiles(result.ProjectPath, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(result.ProjectPath, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith(".git/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
        Assert.Equal(plan.Files.Select(file => file.Path.Replace('\\', '/')).Order(StringComparer.Ordinal), actualFiles);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "frameforge.json")));
        Assert.Equal(recipe, manifest.RootElement.GetProperty("templateId").GetString());
        Assert.Equal("RecipeDemo", manifest.RootElement.GetProperty("variables").GetProperty("projectName").GetString());

        switch (recipe)
        {
            case "asp-net-core":
                await Run(result.ProjectPath, "dotnet", "build", "-p:EnableSourceControlManagerQueries=false");
                await TestWebApi(result.ProjectPath);
                break;
            case "avalonia":
                await Run(result.ProjectPath, "dotnet", "build", "-p:EnableSourceControlManagerQueries=false");
                await TestAvalonia(sandbox.Root, result.ProjectPath);
                break;
            case "react":
                await Npm(result.ProjectPath, "install", "--prefix", ".", "--workspaces=false", "--ignore-scripts", "--no-audit", "--no-fund");
                await Npm(result.ProjectPath, "run", "build", "--prefix", ".", "--workspaces=false", "--ignore-scripts");
                await WriteAndRunNode(result.ProjectPath, "react-smoke.mjs", ReactSmoke);
                break;
            case "fastapi":
                await TestFastApi(result.ProjectPath);
                break;
            case "nextjs":
                await Npm(result.ProjectPath, "install", "--prefix", ".", "--workspaces=false", "--ignore-scripts", "--no-audit", "--no-fund");
                await Npm(result.ProjectPath, "run", "build", "--prefix", ".", "--workspaces=false", "--ignore-scripts");
                await WriteAndRunNode(result.ProjectPath, "next-smoke.mjs", NextSmoke);
                break;
            case "tauri":
                await Run(result.ProjectPath, "cargo", "build", "--locked", "--manifest-path", "src-tauri/Cargo.toml");
                var testOutput = await Run(result.ProjectPath, "cargo", "test", "--locked", "--manifest-path", "src-tauri/Cargo.toml");
                Assert.Contains("1 passed", testOutput, StringComparison.Ordinal);
                break;
        }
    }

    private async Task TestWebApi(string project)
    {
        using var process = Start(project, "dotnet", "run", "--no-build", "--no-launch-profile", "--urls", "http://127.0.0.1:0");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            string? line;
            string? address = null;
            while ((line = await process.StandardOutput.ReadLineAsync(timeout.Token)) is not null)
            {
                output.WriteLine(line);
                const string marker = "Now listening on: ";
                var index = line.IndexOf(marker, StringComparison.Ordinal);
                if (index >= 0)
                {
                    address = line[(index + marker.Length)..].Trim();
                    break;
                }
            }

            Assert.NotNull(address);
            using var client = new HttpClient();
            using var response = await client.GetAsync(new Uri(new Uri(address), "/weatherforecast"), timeout.Token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            Assert.Equal(5, json.RootElement.GetArrayLength());
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }

    private async Task TestAvalonia(string root, string project)
    {
        var testDirectory = Path.Combine(root, "avalonia-check");
        Directory.CreateDirectory(testDirectory);
        await File.WriteAllTextAsync(Path.Combine(testDirectory, "Check.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup>
              <ItemGroup><ProjectReference Include="../RecipeDemo/RecipeDemo.csproj" /></ItemGroup>
            </Project>
            """);
        await File.WriteAllTextAsync(Path.Combine(testDirectory, "Program.cs"), """
            using System;
            using RecipeDemo;
            var app = new App();
            if (app.GetType().FullName != "RecipeDemo.App" || typeof(MainWindow).BaseType is null)
                throw new Exception("Application Avalonia invalide");
            Console.WriteLine("Avalonia : application et fenêtre vérifiées");
            """);
        Assert.True(File.Exists(Path.Combine(project, "MainWindow.axaml")));
        await Run(testDirectory, "dotnet", "build", "-p:EnableSourceControlManagerQueries=false");
        await Run(testDirectory, "dotnet", "run", "--no-build");
    }

    private async Task TestFastApi(string project)
    {
        var python = Environment.GetEnvironmentVariable("FRAMEFORGE_RECIPES_PYTHON") ?? "python3";
        await Run(project, python, "-m", "venv", ".venv");
        var venvPython = Path.Combine(project, ".venv", OperatingSystem.IsWindows() ? "Scripts/python.exe" : "bin/python");
        await Run(project, venvPython, "-m", "pip", "install", "--disable-pip-version-check", "-r", "requirements.txt");
        await Run(project, venvPython, "-m", "compileall", "-q", "app");
        var script = Path.Combine(project, "fastapi-smoke.py");
        await File.WriteAllTextAsync(script, FastApiSmoke);
        await Run(project, venvPython, script);
    }

    private Task<string> Npm(string directory, params string[] arguments)
    {
        if (OperatingSystem.IsWindows())
        {
            var searchDirectories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            var command = ResolveWindowsNpmCommand(searchDirectories, arguments);
            return Run(directory, command.Executable, command.Arguments.ToArray());
        }

        return Run(directory, "npm", arguments);
    }

    internal static ProcessCommand ResolveWindowsNpmCommand(IEnumerable<string> searchDirectories, string[] arguments)
    {
        var prefix = ProcessCommandResolver.ResolveWindowsNpm(searchDirectories, ["--version"]);
        return new ProcessCommand(prefix.Executable, [prefix.Arguments[0], .. arguments]);
    }

    private async Task WriteAndRunNode(string directory, string name, string content)
    {
        await File.WriteAllTextAsync(Path.Combine(directory, name), content);
        await Run(directory, "node", name);
    }

    private async Task<string> Run(string directory, string executable, params string[] arguments)
    {
        output.WriteLine("$ {0} {1}", executable, string.Join(" ", arguments));
        using var process = Start(directory, executable, arguments);
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }

        var text = await stdout;
        var errors = await stderr;
        output.WriteLine(text);
        output.WriteLine(errors);
        Assert.True(process.ExitCode == 0, $"{executable} a échoué ({process.ExitCode}).\n{text}\n{errors}");
        return text + errors;
    }

    private static Process Start(string directory, string executable, params string[] arguments)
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

        return Process.Start(start) ?? throw new InvalidOperationException($"Impossible de lancer {executable}.");
    }

    private const string FastApiSmoke = """
        import asyncio, json
        from app.main import app

        async def run():
            messages = []
            async def receive():
                return {"type": "http.request", "body": b"", "more_body": False}
            async def send(message):
                messages.append(message)
            await app({"type": "http", "asgi": {"version": "3.0"}, "http_version": "1.1",
                       "method": "GET", "scheme": "http", "path": "/", "raw_path": b"/",
                       "query_string": b"", "headers": [], "server": ("localhost", 80),
                       "client": ("localhost", 1234), "root_path": ""}, receive, send)
            assert messages[0]["status"] == 200
            assert json.loads(messages[1]["body"]) == {"message": "Bonjour depuis FastAPI"}
            print("FastAPI : réponse ASGI vérifiée")
        asyncio.run(run())
        """;

    private const string ReactSmoke = """
        import { createServer } from 'vite';
        import { createElement } from 'react';
        import { renderToString } from 'react-dom/server';
        const server = await createServer({ server: { middlewareMode: true }, appType: 'custom' });
        try {
          const { default: App } = await server.ssrLoadModule('/src/App.tsx');
          const html = renderToString(createElement(App));
          if (!html.includes('Vite') || !html.includes('React')) throw new Error(html);
          console.log('React : rendu serveur vérifié');
        } finally { await server.close(); }
        """;

    private const string NextSmoke = """
        import next from 'next';
        import { createServer } from 'node:http';
        process.env.NEXT_TELEMETRY_DISABLED = '1';
        const app = next({ dev: false, hostname: '127.0.0.1', port: 0 });
        await app.prepare();
        const server = createServer(app.getRequestHandler());
        await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
        try {
          const response = await fetch(`http://127.0.0.1:${server.address().port}/`);
          const body = await response.text();
          if (!response.ok || !body.includes('Bienvenue sur Next.js')) throw new Error(`HTTP ${response.status}`);
          console.log('Next.js : réponse HTTP vérifiée');
        } finally {
          await new Promise(resolve => server.close(resolve));
          await app.close();
        }
        """;
}

internal sealed class Sandbox : IDisposable
{
    private readonly Dictionary<string, string?> original = [];
    public string Root { get; }

    public Sandbox()
    {
        Root = Path.Combine(AppContext.BaseDirectory, ".validation", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        foreach (var file in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
        {
            File.WriteAllText(Path.Combine(Root, file), "<Project />\n");
        }

        var rustup = Environment.GetEnvironmentVariable("RUSTUP_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rustup");
        Set("RUSTUP_HOME", rustup);
        foreach (var variable in new[] { "HOME", "USERPROFILE", "DOTNET_CLI_HOME", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "XDG_DATA_HOME", "TMPDIR", "TMP", "TEMP", "NUGET_PACKAGES", "CARGO_HOME", "npm_config_cache", "PIP_CACHE_DIR" })
        {
            var directory = Path.Combine(Root, "environment", variable);
            Directory.CreateDirectory(directory);
            Set(variable, directory);
        }

        Set("DOTNET_CLI_TELEMETRY_OPTOUT", "1");
        Set("DOTNET_CLI_USE_MSBUILD_SERVER", "0");
        Set("MSBUILDDISABLENODEREUSE", "1");
        Set("UseSharedCompilation", "false");
        Set("DOTNET_NOLOGO", "1");
        Set("NEXT_TELEMETRY_DISABLED", "1");
        Set("PIP_DISABLE_PIP_VERSION_CHECK", "1");
    }

    private void Set(string key, string value)
    {
        original[key] = Environment.GetEnvironmentVariable(key);
        Environment.SetEnvironmentVariable(key, value);
    }

    public void Dispose()
    {
        foreach (var (key, value) in original)
        {
            Environment.SetEnvironmentVariable(key, value);
        }

        Directory.Delete(Root, recursive: true);
    }
}
