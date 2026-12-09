using FrameForge.Server.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace FrameForge.Server.Tests;

internal sealed class ServerTestDirectory : IDisposable
{
    public string DirectoryPath { get; } = Path.Combine(
        Directory.GetCurrentDirectory(), ".server-tests", Guid.NewGuid().ToString("N"));

    public WebApplication CreateApplication(params string[] additionalArguments) =>
        ServerApplication.Create(
        [
            "--urls", "http://127.0.0.1:0",
            $"--{ServerStorageOptions.DataDirectoryConfigurationKey}", DirectoryPath,
            "--Logging:LogLevel:Default", "Warning",
            .. additionalArguments
        ]);

    public static HttpClient CreateClient(WebApplication application)
    {
        var server = application.Services.GetRequiredService<IServer>();
        var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        return new HttpClient { BaseAddress = new Uri(address) };
    }

    public void Dispose()
    {
        if (Directory.Exists(DirectoryPath))
        {
            Directory.Delete(DirectoryPath, recursive: true);
        }
    }
}
