using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using FrameForge.Server;

namespace FrameForge.Server.Tests;

public sealed class ServerApplicationTests
{
    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("10.0.0.2", true)]
    public void RequiresHttps_OnlyForNonLoopbackAddresses(string address, bool expected)
    {
        Assert.Equal(expected, ServerTransportPolicy.RequiresHttps(IPAddress.Parse(address)));
    }

    [Fact]
    public void RequiresHttps_WhenRemoteAddressIsUnknown()
    {
        Assert.True(ServerTransportPolicy.RequiresHttps(null));
    }

    [Fact]
    public async Task ApiServesCatalogAndDocumentsEveryActualRouteAndMethod()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        try
        {
            var server = app.Services.GetRequiredService<IServer>();
            var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address) };

            var health = await client.GetFromJsonAsync<HealthResponse>("/api/v1/health");
            Assert.Equal("ok", health?.Status);

            using var catalogResponse = await client.GetAsync("/api/v1/catalog");
            Assert.Equal(HttpStatusCode.OK, catalogResponse.StatusCode);
            var catalog = await catalogResponse.Content.ReadAsStringAsync();
            Assert.Contains("asp-net-core", catalog, StringComparison.Ordinal);

            using var frameworkResponse = await client.GetAsync("/api/v1/frameworks/react");
            Assert.Equal(HttpStatusCode.OK, frameworkResponse.StatusCode);

            using var missingFrameworkResponse = await client.GetAsync("/api/v1/frameworks/unknown");
            Assert.Equal(HttpStatusCode.NotFound, missingFrameworkResponse.StatusCode);

            using var openApiResponse = await client.GetAsync("/openapi/v1.json");
            Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);
            var openApi = await openApiResponse.Content.ReadAsStringAsync();
            using var specification = JsonDocument.Parse(openApi);
            Assert.StartsWith("3.1.", specification.RootElement.GetProperty("openapi").GetString());
            var documentedPaths = specification.RootElement.GetProperty("paths");
            var apiRoutes = app.Services.GetRequiredService<EndpointDataSource>()
                .Endpoints.OfType<RouteEndpoint>()
                .Select(endpoint => endpoint.RoutePattern.RawText!)
                .Where(route => route.StartsWith("/api/v1/", StringComparison.Ordinal))
                .Distinct().Order(StringComparer.Ordinal);
            Assert.Equal(apiRoutes, documentedPaths.EnumerateObject().Select(path => path.Name).Order(StringComparer.Ordinal));
            foreach (var endpoint in app.Services.GetRequiredService<EndpointDataSource>()
                .Endpoints.OfType<RouteEndpoint>()
                .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/api/v1/", StringComparison.Ordinal)))
            {
                foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
                {
                    Assert.True(documentedPaths.GetProperty(endpoint.RoutePattern.RawText!)
                        .TryGetProperty(method.ToLowerInvariant(), out _));
                }
            }
            Assert.True(documentedPaths.GetProperty("/api/v1/frameworks/{id}")
                .GetProperty("get").GetProperty("responses").GetProperty("200")
                .GetProperty("content").GetProperty("application/json").GetProperty("schema")
                .TryGetProperty("$ref", out _));
            Assert.True(documentedPaths.GetProperty("/api/v1/recipes/{id}")
                .GetProperty("get").GetProperty("responses").TryGetProperty("404", out _));

            using var writeResponse = await client.PostAsync("/api/v1/catalog", content: null);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, writeResponse.StatusCode);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Fact]
    public async Task ForwardedHeadersFromTrustedProxySetHttpsAndRateLimitClientAddress()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication("--FrameForge:TrustedProxies", "127.0.0.1");
        await app.StartAsync();
        try
        {
            var server = app.Services.GetRequiredService<IServer>();
            var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address) };

            for (var index = 1; index <= 121; index++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health");
                request.Headers.TryAddWithoutValidation("X-Forwarded-For", $"198.51.100.{index}");
                request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

                using var response = await client.SendAsync(request);

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Fact]
    public async Task ForwardedHeadersAreIgnoredWhenNoTrustedProxyIsConfigured()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        try
        {
            var server = app.Services.GetRequiredService<IServer>();
            var address = server.Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/health");
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", "203.0.113.8");

            using var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private sealed record HealthResponse(string Status);
}
