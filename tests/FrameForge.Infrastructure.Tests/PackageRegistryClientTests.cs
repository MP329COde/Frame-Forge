using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class PackageRegistryClientTests
{
    [Fact]
    public async Task ConsentIsRequiredBeforeAnyRegistryOrAdvisoryRequest()
    {
        var handler = new StubHandler((_, _) => throw new InvalidOperationException("Unexpected network request."));
        using var client = new PackageRegistryClient(handler);

        var check = await client.CheckAsync(PackageEcosystem.Npm, "left-pad", "1.0.0", "1.0.0", false);

        Assert.Equal(PackageRegistryStatus.ConsentRequired, check.RegistryStatus);
        Assert.Equal(PackageAdvisoryStatus.ConsentRequired, check.AdvisoryStatus);
        Assert.Equal(DependencyUpdateStatus.Unverified, check.Update.Status);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(PackageEcosystem.NuGet, "Newtonsoft.Json", "https://api.nuget.org/v3-flatcontainer/newtonsoft.json/index.json")]
    [InlineData(PackageEcosystem.Npm, "left-pad", "https://registry.npmjs.org/left-pad")]
    [InlineData(PackageEcosystem.Python, "requests", "https://pypi.org/pypi/requests/json")]
    [InlineData(PackageEcosystem.Cargo, "serde", "https://crates.io/api/v1/crates/serde")]
    public async Task QueriesOnlyOfficialRegistryAndOsvEndpointsAfterConsent(
        PackageEcosystem ecosystem, string packageName, string registryUri)
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsoluteUri == registryUri)
            {
                return JsonResponse(ecosystem switch
                {
                    PackageEcosystem.NuGet => """{"versions":["1.0.0","1.4.0","2.0.0","3.0.0-rc.1"]}""",
                    PackageEcosystem.Npm => """{"versions":{"1.0.0":{},"1.4.0":{},"2.0.0":{},"3.0.0-beta":{}}}""",
                    PackageEcosystem.Python => """{"releases":{"1.0.0":[{"yanked":false,"packagetype":"sdist","filename":"package-1.0.0.tar.gz"}],"1.4.0":[{"yanked":false,"packagetype":"bdist_wheel","filename":"package-1.4.0-py3-none-any.whl"}],"2.0.0":[{"yanked":false,"packagetype":"sdist","filename":"package-2.0.0.tar.gz"}],"3.0.0rc1":[{"yanked":false,"packagetype":"sdist","filename":"package-3.0.0rc1.tar.gz"}]}}""",
                    _ => """{"versions":[{"num":"1.0.0","yanked":false},{"num":"1.4.0","yanked":false},{"num":"2.0.0","yanked":false},{"num":"3.0.0-beta","yanked":false},{"num":"1.5.0","yanked":true}]}"""
                });
            }

            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.osv.dev/v1/query", request.RequestUri!.AbsoluteUri);
            return JsonResponse("{}");
        });
        using var client = new PackageRegistryClient(handler);

        var check = await client.CheckAsync(ecosystem, packageName, "1.0.0", "1.0.0", true);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains(new Uri(registryUri), handler.Requests);
        Assert.Contains(new Uri("https://api.osv.dev/v1/query"), handler.Requests);
        Assert.True(check.RegistryStatus == PackageRegistryStatus.Available, check.Notice);
        Assert.Equal("1.4.0", check.Update.RecommendedVersion);
        Assert.Equal("2.0.0", check.Update.HigherMajorVersion);
        Assert.Equal(PackageAdvisoryStatus.Verified, check.AdvisoryStatus);
        Assert.Empty(check.Advisories);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, uri => Assert.Equal(Uri.UriSchemeHttps, uri.Scheme));
    }

    [Fact]
    public async Task AdvisoryFindingsComeFromOsv()
    {
        var handler = new StubHandler((request, _) => request.RequestUri!.Host == "registry.npmjs.org"
            ? JsonResponse("""{"versions":{"1.1.0":{}}}""")
            : JsonResponse("""{"vulns":[{"id":"GHSA-1234-5678-abcd","summary":"Published issue"}]}"""));
        using var client = new PackageRegistryClient(handler);

        var check = await client.CheckAsync(PackageEcosystem.Npm, "safe-name", "1.0.0", "1.0.0", true);

        var advisory = Assert.Single(check.Advisories);
        Assert.Equal("GHSA-1234-5678-abcd", advisory.Id);
        Assert.Equal("https://osv.dev/vulnerability/GHSA-1234-5678-abcd", advisory.Source.AbsoluteUri);
        Assert.Equal(PackageAdvisoryStatus.Verified, check.AdvisoryStatus);
    }

    [Fact]
    public async Task PythonVersionsRequireAnAvailableNonYankedInstallableArtifact()
    {
        var handler = new StubHandler((_, _) => JsonResponse("""
            {"releases":{
              "1.1.0":[{"yanked":false,"packagetype":"sdist","filename":"pkg-1.1.0.tar.gz"}],
              "1.2.0":[],
              "1.3.0":[{"yanked":true}],
              "1.4.0":[{"yanked":false,"packagetype":"bdist_egg","filename":"pkg.egg"}],
              "1.5.0":[{"yanked":true},{"yanked":false,"packagetype":"bdist_wheel","filename":"pkg-1.5.0-py3-none-any.whl"}],
              "2.0.0":[{"yanked":true}],
              "3.0.0":[{"yanked":false,"packagetype":"sdist","filename":"pkg-3.0.0.zip"}]
            }}
            """));
        using var client = new PackageRegistryClient(handler);

        var result = await client.CheckAsync(PackageEcosystem.Python, "requests", "1.0.0", null, true);

        Assert.Equal(PackageRegistryStatus.Available, result.RegistryStatus);
        Assert.Equal(["1.1.0", "1.5.0", "3.0.0"], result.StableVersions);
        Assert.Equal("1.5.0", result.Update.RecommendedVersion);
        Assert.Equal("3.0.0", result.Update.HigherMajorVersion);
        Assert.Contains("3.0.0", result.Update.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PythonMissingArtifactStateRemainsUnverified()
    {
        var handler = new StubHandler((_, _) =>
            JsonResponse("""{"releases":{"1.1.0":[{"packagetype":"sdist","filename":"pkg.tar.gz"}]}}"""));
        using var client = new PackageRegistryClient(handler);

        var result = await client.CheckAsync(PackageEcosystem.Python, "requests", "1.0.0", null, true);

        Assert.Equal(PackageRegistryStatus.Unverified, result.RegistryStatus);
        Assert.Equal(DependencyUpdateStatus.Unverified, result.Update.Status);
    }

    [Fact]
    public async Task RegistryFailureLeavesUpdatesUnverifiedEvenWhenAdvisorySourceAnswers()
    {
        var handler = new StubHandler((request, _) => request.RequestUri!.Host == "registry.npmjs.org"
            ? new(HttpStatusCode.ServiceUnavailable)
            : JsonResponse("{}"));
        using var client = new PackageRegistryClient(handler);

        var check = await client.CheckAsync(PackageEcosystem.Npm, "safe-name", "1.0.0", "1.0.0", true);

        Assert.Equal(PackageRegistryStatus.Unverified, check.RegistryStatus);
        Assert.Equal(DependencyUpdateStatus.Unverified, check.Update.Status);
        Assert.Equal(PackageAdvisoryStatus.Verified, check.AdvisoryStatus);
    }

    [Fact]
    public async Task InvalidPackageNamesNeverReachTheNetwork()
    {
        var handler = new StubHandler((_, _) => throw new InvalidOperationException("Unexpected network request."));
        using var client = new PackageRegistryClient(handler);

        var check = await client.CheckAsync(PackageEcosystem.Cargo, "crate/attacker", "1.0.0", "1.0.0", true);

        Assert.Equal(PackageRegistryStatus.Unverified, check.RegistryStatus);
        Assert.Equal(PackageAdvisoryStatus.Unverified, check.AdvisoryStatus);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task NpmPackumentFindsStableCompatibleVersionEvenWhenLatestIsMajor()
    {
        var handler = new StubHandler((request, _) =>
        {
            Assert.Contains(request.Headers.Accept,
                value => value.MediaType == "application/vnd.npm.install-v1+json");
            return JsonResponse("""{"dist-tags":{"latest":"19.3.1"},"versions":{"18.0.0":{},"18.3.1":{"dependencies":{"a":"b"}},"19.3.1":{},"20.0.0-beta.1":{}}}""");
        });
        using var client = new PackageRegistryClient(handler);

        var result = await client.CheckAsync(PackageEcosystem.Npm, "react", "18.0.0", null, true);

        Assert.Equal(PackageRegistryStatus.Available, result.RegistryStatus);
        Assert.Equal(DependencyUpdateStatus.UpdateAvailable, result.Update.Status);
        Assert.Equal("18.3.1", result.Update.RecommendedVersion);
    }

    [Fact]
    public async Task NpmAbbreviatedMetadataMayExceedOneMiB()
    {
        var metadata = new string('x', 1_100_000);
        var handler = new StubHandler((_, _) =>
            JsonResponse("{\"versions\":{\"18.0.0\":{\"description\":\"" + metadata
                + "\"},\"18.3.1\":{},\"19.0.0\":{}}}"));
        using var client = new PackageRegistryClient(handler);

        var result = await client.CheckAsync(PackageEcosystem.Npm, "react", "18.0.0", null, true);

        Assert.Equal(PackageRegistryStatus.Available, result.RegistryStatus);
        Assert.Equal("18.3.1", result.Update.RecommendedVersion);
    }

    [Fact]
    public async Task DuplicateNpmVersionKeysRemainUnverified()
    {
        var handler = new StubHandler((_, _) =>
            JsonResponse("""{"versions":{"18.0.0":{},"18.0.0":{}}}"""));
        using var client = new PackageRegistryClient(handler);

        var result = await client.CheckAsync(PackageEcosystem.Npm, "react", "18.0.0", null, true);

        Assert.Equal(PackageRegistryStatus.Unverified, result.RegistryStatus);
        Assert.Equal(DependencyUpdateStatus.Unverified, result.Update.Status);
    }

    [Fact]
    public async Task OversizedNpmDocumentAndIncompleteOsvResultRemainUnverified()
    {
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.Host == "api.osv.dev")
            {
                return JsonResponse("""{"next_page_token":"more"}""");
            }

            var response = JsonResponse("{}");
            response.Content.Headers.ContentLength = 33_554_433;
            return response;
        });
        using var client = new PackageRegistryClient(handler);

        var result = await client.CheckAsync(PackageEcosystem.Npm, "react", "18.0.0", "18.0.0", true);

        Assert.Equal(PackageRegistryStatus.Unverified, result.RegistryStatus);
        Assert.Equal(PackageAdvisoryStatus.Unverified, result.AdvisoryStatus);
    }

    [Fact]
    public async Task TimeoutIncludesStreamingResponseBody()
    {
        var handler = new StubHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new StalledStream())
        });
        using var client = new PackageRegistryClient(handler, TimeSpan.FromMilliseconds(100));

        var result = await client.CheckAsync(PackageEcosystem.Npm, "react", "18.0.0", null, true);

        Assert.Equal(PackageRegistryStatus.Unverified, result.RegistryStatus);
        Assert.Contains("Délai", result.Notice, StringComparison.Ordinal);
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public ConcurrentQueue<Uri> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request.RequestUri!);
            return Task.FromResult(respond(request, cancellationToken));
        }
    }

    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
