using System.Net;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed class OfficialToolVersionService
{
    private const int MaximumBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
    private static readonly HttpClient DefaultClient = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    private readonly HttpClient client;

    public OfficialToolVersionService(HttpClient? client = null) => this.client = client ?? DefaultClient;

    public async Task<IReadOnlyList<OfficialToolVersion>> CheckAsync(CancellationToken cancellationToken = default)
    {
        var results = new List<OfficialToolVersion>();
        foreach (var tool in Enum.GetValues<OfficialTool>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await CheckOneAsync(tool, cancellationToken));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return results.AsReadOnly();
    }

    private async Task<OfficialToolVersion> CheckOneAsync(OfficialTool tool, CancellationToken cancellationToken)
    {
        var (source, scope) = tool switch
        {
            OfficialTool.DotnetSdk => ("https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json", "SDK stable le plus élevé parmi les canaux publiés ; support non évalué."),
            OfficialTool.Node => ("https://nodejs.org/dist/index.json", "Version stable la plus élevée publiée ; LTS et support non évalués."),
            OfficialTool.Npm => ("https://registry.npmjs.org/npm/latest", "Étiquette officielle latest de npm ; support non évalué."),
            _ => throw new ArgumentOutOfRangeException(nameof(tool))
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, source);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode != HttpStatusCode.OK
                || response.Content.Headers.ContentLength > MaximumBytes)
            {
                return new(tool, OfficialVersionStatus.Error, null, source, scope);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int count;
            while ((count = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + count > MaximumBytes)
                {
                    return new(tool, OfficialVersionStatus.Error, null, source, scope);
                }
                buffer.Write(chunk, 0, count);
            }

            buffer.Position = 0;
            using var json = await JsonDocument.ParseAsync(buffer, cancellationToken: timeout.Token);
            var versions = tool switch
            {
                OfficialTool.DotnetSdk => json.RootElement.GetProperty("releases-index").EnumerateArray()
                    .Select(item => item.GetProperty("latest-sdk").GetString()).ToArray(),
                OfficialTool.Node => json.RootElement.EnumerateArray()
                    .Select(item => item.GetProperty("version").GetString()).ToArray(),
                OfficialTool.Npm => [json.RootElement.GetProperty("version").GetString()],
                _ => []
            };
            if (versions.Any(value => value is null
                || (!OfficialToolVersionPolicy.TryParseStable(value, out _)
                    && !(value.Contains('-', StringComparison.Ordinal)
                        && OfficialToolVersionPolicy.TryParseStable(value.Split('-', 2)[0], out _)))))
            {
                return new(tool, OfficialVersionStatus.Unknown, null, source, scope);
            }
            var stable = versions.Where(value => value is not null && OfficialToolVersionPolicy.TryParseStable(value, out _))
                .Select(value => value!.TrimStart('v'))
                .OrderByDescending(value => Version.Parse(value))
                .FirstOrDefault();
            return stable is null
                ? new(tool, OfficialVersionStatus.Unknown, null, source, scope)
                : new(tool, OfficialVersionStatus.Published, stable, source, scope);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(tool, OfficialVersionStatus.Error, null, source, scope);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return new(tool, OfficialVersionStatus.Error, null, source, scope);
        }
    }
}
