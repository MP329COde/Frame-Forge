using System.Net;
using System.Text;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class OfficialToolVersionServiceTests
{
    [Fact]
    public async Task QueriesOnlyFixedSourcesAndComparesStableVersions()
    {
        var handler = new FakeHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Content);
            Assert.False(request.Headers.Contains("Cookie"));
            return request.RequestUri!.Host switch
            {
                "builds.dotnet.microsoft.com" => Json("""{"releases-index":[{"latest-sdk":"9.0.400"},{"latest-sdk":"10.0.101"},{"latest-sdk":"11.0.100-preview.1"}]}"""),
                "nodejs.org" => Json("""[{"version":"v24.1.0"},{"version":"v25.0.0"},{"version":"v26.0.0-rc.1"}]"""),
                "registry.npmjs.org" => Json("""{"version":"11.7.0"}"""),
                _ => throw new InvalidOperationException()
            };
        });
        var results = await new OfficialToolVersionService(new HttpClient(handler)).CheckAsync();
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(new[] { "10.0.101", "25.0.0", "11.7.0" }, results.Select(item => item.PublishedVersion));
        Assert.Equal(OfficialVersionComparison.Older, OfficialToolVersionPolicy.Compare(results[0], ["9.0.400", "10.0.100"]));
        Assert.Equal(OfficialVersionComparison.Equal, OfficialToolVersionPolicy.Compare(results[1], ["v25.0.0"]));
        Assert.Equal(OfficialVersionComparison.Newer, OfficialToolVersionPolicy.Compare(results[2], ["12.0.0"]));
        Assert.Equal(OfficialVersionComparison.Unknown, OfficialToolVersionPolicy.Compare(results[0], ["10.0.100-preview.1"]));
        Assert.Equal(OfficialVersionComparison.Unknown, OfficialToolVersionPolicy.Compare(results[0], []));
    }

    [Fact]
    public async Task RedirectOversizedAndMalformedResponsesAreNotPublished()
    {
        var index = 0;
        var service = new OfficialToolVersionService(new HttpClient(new FakeHandler(_ =>
        {
            index++;
            return index switch
            {
                1 => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://example.org/") } },
                2 => Json(new string('x', 2 * 1024 * 1024 + 1)),
                _ => Json("""{"version":"not-a-version"}""")
            };
        })));
        var results = await service.CheckAsync();
        Assert.Equal(new[] { OfficialVersionStatus.Error, OfficialVersionStatus.Error, OfficialVersionStatus.Unknown }, results.Select(item => item.Status));
        Assert.All(results, result => Assert.Null(result.PublishedVersion));
    }

    [Fact]
    public async Task CancellationDoesNotReturnPartialResults()
    {
        using var cts = new CancellationTokenSource();
        var service = new OfficialToolVersionService(new HttpClient(new FakeHandler(_ =>
        {
            cts.Cancel();
            return Json("""{"releases-index":[]}""");
        })));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckAsync(cts.Token));
    }

    private static HttpResponseMessage Json(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(respond(request));
        }
    }
}
