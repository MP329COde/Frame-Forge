using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class ApplicationModuleGenerationTests
{
    [Theory]
    [InlineData("auth")]
    [InlineData("orm")]
    [InlineData("i18n")]
    public async Task IndividualModulesGenerateAndCompile(string module)
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"application-module-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "ApplicationApi", root, [module]);
            Assert.True(plan.ModuleResolutionSucceeded);
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json")).GenerateAsync(plan);
            await RunAsync(result.ProjectPath, "build", "-warnaserror");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CombinedModulesCompileAndRunWithExplicitIdentityOptIn()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"application-modules-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "ApplicationApi", root, ["auth", "orm", "i18n"]);
            Assert.True(plan.ModuleResolutionSucceeded);
            Assert.Contains(plan.Modules, module => module.Definition.Id == "db" && module.IsAutomaticallyAdded);
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json")).GenerateAsync(plan);
            await RunAsync(result.ProjectPath, "build", "-warnaserror");

            await CheckServerAsync(result.ProjectPath, enableIdentity: false);
            await CheckServerAsync(result.ProjectPath, enableIdentity: true);
            await CheckIdentityStoreAsync(root);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task CheckIdentityStoreAsync(string root)
    {
        var probe = Path.Combine(root, "IdentityProbe");
        Directory.CreateDirectory(probe);
        await File.WriteAllTextAsync(Path.Combine(probe, "Directory.Packages.props"),
            "<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>");
        await File.WriteAllTextAsync(Path.Combine(probe, "Directory.Build.props"), "<Project />");
        await File.WriteAllTextAsync(Path.Combine(probe, "Directory.Build.targets"), "<Project />");
        await File.WriteAllTextAsync(Path.Combine(probe, "IdentityProbe.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <EnableSourceControlManagerQueries>false</EnableSourceControlManagerQueries>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="../ApplicationApi/ApplicationApi.csproj" />
                <PackageReference Include="Microsoft.EntityFrameworkCore.Sqlite" Version="10.0.16" />
                <PackageReference Include="SQLitePCLRaw.bundle_e_sqlite3" Version="2.1.14" />
              </ItemGroup>
            </Project>
            """);
        await File.WriteAllTextAsync(Path.Combine(probe, "Program.cs"), """
            using FrameForge.GeneratedIdentity;
            using Microsoft.AspNetCore.Identity;
            using Microsoft.Data.Sqlite;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.Extensions.DependencyInjection;

            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<IdentityDataContext>(options => options.UseSqlite(connection));
            services.AddIdentityCore<IdentityUser>().AddEntityFrameworkStores<IdentityDataContext>();
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().Database.EnsureCreatedAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = new IdentityUser { UserName = "demo", Email = "demo@example.invalid" };
            if (!(await users.CreateAsync(user, "Demo-password-9!")).Succeeded
                || !await users.CheckPasswordAsync(user, "Demo-password-9!")
                || await users.CheckPasswordAsync(user, "incorrect"))
            {
                throw new InvalidOperationException("Le stockage ou la vérification Identity a échoué.");
            }
            scope.ServiceProvider.GetRequiredService<IdentityDataContext>().ChangeTracker.Clear();
            if (await users.FindByNameAsync("demo") is null)
            {
                throw new InvalidOperationException("Le compte n'a pas été persisté.");
            }
            """);
        await RunAsync(probe, "run");
    }

    private static async Task CheckServerAsync(string projectPath, bool enableIdentity)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var start = CreateStartInfo(projectPath, "run", "--no-build", "--no-launch-profile");
        start.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["FrameForge__Identity__EnableEndpoints"] = enableIdentity ? "true" : "false";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            HttpResponseMessage? response = null;
            for (var attempt = 0; attempt < 100; attempt++)
            {
                if (process.HasExited)
                {
                    throw new InvalidOperationException($"Serveur arrêté : {await stdout}\n{await stderr}");
                }

                try
                {
                    response = await client.GetAsync("/frameforge/culture");
                    break;
                }
                catch (HttpRequestException)
                {
                    await Task.Delay(100);
                }
            }

            Assert.NotNull(response);
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Contains("Bonjour", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, "/frameforge/culture");
            request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));
            using var english = await client.SendAsync(request);
            var body = await english.Content.ReadAsStringAsync();
            Assert.Contains("\"culture\":\"en\"", body, StringComparison.Ordinal);
            Assert.Contains("Hello", body, StringComparison.Ordinal);

            using var unsupportedRequest = new HttpRequestMessage(HttpMethod.Get, "/frameforge/culture");
            unsupportedRequest.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("de"));
            using var fallback = await client.SendAsync(unsupportedRequest);
            Assert.Contains("\"culture\":\"fr\"", await fallback.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            using var identity = await client.GetAsync("/auth/manage/info");
            Assert.Equal(enableIdentity ? HttpStatusCode.Unauthorized : HttpStatusCode.NotFound, identity.StatusCode);

            using var weather = await client.GetAsync("/weatherforecast");
            Assert.Equal(HttpStatusCode.OK, weather.StatusCode);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync();
            await Task.WhenAll(stdout, stderr);
        }
    }

    private static async Task RunAsync(string directory, params string[] arguments)
    {
        using var process = Process.Start(CreateStartInfo(directory, arguments))!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"{await stdout}\n{await stderr}");
    }

    private static ProcessStartInfo CreateStartInfo(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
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

        return start;
    }
}
