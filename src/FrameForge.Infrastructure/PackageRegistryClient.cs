using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public enum PackageRegistryStatus
{
    Available,
    ConsentRequired,
    Unverified
}

public enum PackageAdvisoryStatus
{
    Verified,
    ConsentRequired,
    Unverified
}

public sealed record PackageAdvisory(string Id, string Summary, Uri Source);

public sealed record PackageRegistryCheck(
    PackageRegistryStatus RegistryStatus,
    string RegistrySource,
    IReadOnlyList<string> StableVersions,
    DependencyUpdateDecision Update,
    PackageAdvisoryStatus AdvisoryStatus,
    string AdvisorySource,
    IReadOnlyList<PackageAdvisory> Advisories,
    string? Notice);

public sealed class PackageRegistryClient : IDisposable
{
    private const int MaximumResponseBytes = 1_048_576;
    private const int MaximumNpmResponseBytes = 33_554_432;
    private const int MaximumNpmVersions = 100_000;
    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(12);
    private readonly HttpClient client;
    private readonly TimeSpan requestTimeout;

    public PackageRegistryClient() : this(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    })
    {
    }

    public PackageRegistryClient(HttpMessageHandler handler, TimeSpan? requestTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        this.requestTimeout = requestTimeout ?? DefaultRequestTimeout;
        if (this.requestTimeout <= TimeSpan.Zero || this.requestTimeout > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(requestTimeout));
        }

        client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FrameForge", "1.0"));
    }

    public async Task<PackageRegistryCheck> CheckAsync(
        PackageEcosystem ecosystem,
        string packageName,
        string? currentVersion,
        string? advisoryVersion,
        bool explicitNetworkConsent,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidPackageName(ecosystem, packageName))
        {
            return Unverified("Nom de paquet invalide ou non pris en charge.");
        }

        var registryUri = RegistryUri(ecosystem, packageName);
        if (!explicitNetworkConsent)
        {
            return new(PackageRegistryStatus.ConsentRequired, registryUri.GetLeftPart(UriPartial.Authority),
                [], new(DependencyUpdateStatus.Unverified, currentVersion, null,
                    "Versions non vérifiées : le consentement explicite manque."),
                PackageAdvisoryStatus.ConsentRequired,
                "https://api.osv.dev", [], "Aucune requête réseau n’a été effectuée : consentement explicite requis.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(requestTimeout);
        var versionsTask = GetStableVersionsAsync(ecosystem, packageName, registryUri, timeout.Token);
        var advisoryTask = GetAdvisoriesAsync(ecosystem, packageName, advisoryVersion, timeout.Token);
        try
        {
            await Task.WhenAll(versionsTask, advisoryTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(PackageRegistryStatus.Unverified, registryUri.GetLeftPart(UriPartial.Authority), [],
                new(DependencyUpdateStatus.Unverified, currentVersion, null, "Délai réseau dépassé ; versions non vérifiées."),
                PackageAdvisoryStatus.Unverified, "https://api.osv.dev", [],
                "Délai réseau dépassé ; versions et avis non vérifiés.");
        }

        var versions = await versionsTask.ConfigureAwait(false);
        var advisoryResult = await advisoryTask.ConfigureAwait(false);
        var update = versions.Status == PackageRegistryStatus.Available
            ? DependencyUpdatePolicy.Recommend(currentVersion, versions.Values)
            : new DependencyUpdateDecision(DependencyUpdateStatus.Unverified, currentVersion, null,
                "Le registre officiel n’a pas fourni de versions vérifiables.");
        return new(versions.Status, registryUri.GetLeftPart(UriPartial.Authority), versions.Values, update,
            advisoryResult.Status, "https://api.osv.dev", advisoryResult.Advisories,
            versions.Notice ?? advisoryResult.Notice);
    }

    private async Task<(PackageRegistryStatus Status, IReadOnlyList<string> Values, string? Notice)> GetStableVersionsAsync(
        PackageEcosystem ecosystem,
        string packageName,
        Uri uri,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (ecosystem == PackageEcosystem.Npm)
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.npm.install-v1+json"));
            }

            var limit = ecosystem == PackageEcosystem.Npm ? MaximumNpmResponseBytes : MaximumResponseBytes;
            using var response = await SendAsync(request, uri, limit, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (PackageRegistryStatus.Unverified, [], "Le registre officiel n’a pas confirmé les versions.");
            }

            var bytes = await ReadBoundedAsync(response.Content, limit, cancellationToken).ConfigureAwait(false);
            if (ecosystem == PackageEcosystem.Npm)
            {
                return (PackageRegistryStatus.Available, ParseNpmVersions(bytes, cancellationToken), null);
            }

            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            ValidateJson(document.RootElement);
            var values = ParseVersions(ecosystem, document.RootElement);
            return (PackageRegistryStatus.Available, values, null);
        }
        catch (Exception exception) when (IsRequestFailure(exception) && !cancellationToken.IsCancellationRequested)
        {
            return (PackageRegistryStatus.Unverified, [], "Consultation du registre indisponible ; versions non vérifiées.");
        }
    }

    private async Task<(PackageAdvisoryStatus Status, IReadOnlyList<PackageAdvisory> Advisories, string? Notice)>
        GetAdvisoriesAsync(PackageEcosystem ecosystem, string packageName, string? currentVersion,
            CancellationToken cancellationToken)
    {
        if (!DependencyUpdatePolicy.TryParseStableVersion(currentVersion, out var normalized)
            || !string.Equals(currentVersion, normalized, StringComparison.Ordinal))
        {
            return (PackageAdvisoryStatus.Unverified, [],
                "Aucune version stable locale unique : les avis de sécurité restent non vérifiés.");
        }

        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(new
            {
                package = new { name = packageName, ecosystem = OsvEcosystem(ecosystem) },
                version = normalized
            });
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.osv.dev/v1/query")
            {
                Content = new ByteArrayContent(body)
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await SendAsync(request, new Uri("https://api.osv.dev/v1/query"),
                MaximumResponseBytes, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (PackageAdvisoryStatus.Unverified, [],
                    "La source publique OSV n’a pas fourni de résultat vérifiable.");
            }

            var bytes = await ReadBoundedAsync(response.Content, MaximumResponseBytes, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            ValidateJson(document.RootElement);
            var advisories = ParseAdvisories(document.RootElement);
            return (PackageAdvisoryStatus.Verified, advisories, null);
        }
        catch (Exception exception) when (IsRequestFailure(exception) && !cancellationToken.IsCancellationRequested)
        {
            return (PackageAdvisoryStatus.Unverified, [],
                "La source publique OSV est indisponible ; les avis restent non vérifiés.");
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        Uri expectedUri,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        RequireOfficialHttps(expectedUri);
        using (request)
        {
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            var actualUri = response.RequestMessage?.RequestUri;
            if (actualUri is not null && (!actualUri.Equals(expectedUri) || actualUri.Scheme != Uri.UriSchemeHttps))
            {
                response.Dispose();
                throw new HttpRequestException("La réponse ne provient pas de l’URI officielle attendue.");
            }

            if (response.Content.Headers.ContentLength > maximumBytes)
            {
                response.Dispose();
                throw new InvalidDataException("La réponse du registre dépasse la limite autorisée.");
            }

            return response;
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, int maximumBytes, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maximumBytes)
            {
                throw new InvalidDataException("La réponse du registre dépasse la limite autorisée.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static IReadOnlyList<string> ParseVersions(PackageEcosystem ecosystem, JsonElement root)
    {
        var versions = new List<string>();
        switch (ecosystem)
        {
            case PackageEcosystem.NuGet:
                var nuget = GetProperty(root, "versions", JsonValueKind.Array);
                foreach (var value in nuget.EnumerateArray())
                {
                    if (value.ValueKind == JsonValueKind.String)
                    {
                        AddStable(versions, value.GetString()!, ecosystem);
                    }
                }

                break;
            case PackageEcosystem.Python:
                var python = GetProperty(root, "releases", JsonValueKind.Object);
                foreach (var value in python.EnumerateObject())
                {
                    if (HasInstallablePythonArtifact(value.Value))
                    {
                        AddStable(versions, value.Name, ecosystem);
                    }
                }

                break;
            case PackageEcosystem.Cargo:
                var cargo = GetProperty(root, "versions", JsonValueKind.Array);
                foreach (var value in cargo.EnumerateArray())
                {
                    if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("yanked", out var yanked)
                        && yanked.ValueKind == JsonValueKind.False
                        && value.TryGetProperty("num", out var number) && number.ValueKind == JsonValueKind.String)
                    {
                        AddStable(versions, number.GetString()!, ecosystem);
                    }
                }

                break;
        }

        if (versions.Count > 20_000)
        {
            throw new InvalidDataException("Le registre dépasse le nombre maximal de versions prises en charge.");
        }

        return versions.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static bool HasInstallablePythonArtifact(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Fichiers de release PyPI invalides.");
        }

        var installable = false;
        foreach (var file in release.EnumerateArray())
        {
            if (file.ValueKind != JsonValueKind.Object || !file.TryGetProperty("yanked", out var yanked)
                || yanked.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new InvalidDataException("Statut de retrait PyPI invalide.");
            }

            if (yanked.ValueKind == JsonValueKind.True)
            {
                continue;
            }

            if (!file.TryGetProperty("packagetype", out var type) || type.ValueKind != JsonValueKind.String
                || !file.TryGetProperty("filename", out var filename) || filename.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("Fichier de release PyPI incomplet.");
            }

            var name = filename.GetString()!;
            var packageType = type.GetString();
            installable |= packageType == "bdist_wheel" && name.EndsWith(".whl", StringComparison.OrdinalIgnoreCase)
                || packageType == "sdist" && (name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        }

        return installable;
    }

    private static IReadOnlyList<string> ParseNpmVersions(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 128 });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new InvalidDataException("Métadonnées npm invalides.");
        }

        var rootNames = new HashSet<string>(StringComparer.Ordinal);
        var versionNames = new HashSet<string>(StringComparer.Ordinal);
        var stable = new List<string>();
        var foundVersions = false;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.TokenType != JsonTokenType.PropertyName || rootNames.Count >= 10_000
                || !rootNames.Add(reader.GetString()!))
            {
                throw new InvalidDataException("Métadonnées npm invalides ou dupliquées.");
            }

            var property = reader.GetString();
            if (!reader.Read())
            {
                throw new InvalidDataException("Métadonnées npm incomplètes.");
            }

            if (property != "versions")
            {
                reader.Skip();
                continue;
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                throw new InvalidDataException("Versions npm invalides.");
            }

            foundVersions = true;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if ((versionNames.Count & 255) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (reader.TokenType != JsonTokenType.PropertyName || versionNames.Count >= MaximumNpmVersions)
                {
                    throw new InvalidDataException("Nombre de versions npm invalide ou trop élevé.");
                }

                var name = reader.GetString()!;
                if (!versionNames.Add(name) || !reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                {
                    throw new InvalidDataException("Version npm invalide ou dupliquée.");
                }

                AddStable(stable, name, PackageEcosystem.Npm);
                reader.Skip();
            }

            if (reader.TokenType != JsonTokenType.EndObject)
            {
                throw new InvalidDataException("Versions npm incomplètes.");
            }
        }

        if (!foundVersions || reader.TokenType != JsonTokenType.EndObject || reader.Read())
        {
            throw new InvalidDataException("Métadonnées npm incomplètes.");
        }

        return stable;
    }

    private static IReadOnlyList<PackageAdvisory> ParseAdvisories(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Réponse OSV invalide.");
        }

        if (root.TryGetProperty("next_page_token", out _))
        {
            throw new InvalidDataException("Réponse OSV paginée.");
        }

        if (!root.TryGetProperty("vulns", out var values))
        {
            return !root.EnumerateObject().Any()
                ? []
                : throw new InvalidDataException("Réponse OSV invalide.");
        }

        if (values.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Réponse OSV invalide ou paginée.");
        }

        if (values.GetArrayLength() > 100)
        {
            throw new InvalidDataException("OSV renvoie plus d’avis que la limite prise en charge.");
        }

        var advisories = new List<PackageAdvisory>();
        foreach (var value in values.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("id", out var idElement)
                || idElement.ValueKind != JsonValueKind.String)
            {
                throw new InvalidDataException("Avis OSV invalide.");
            }

            var id = idElement.GetString()!;
            if (!Regex.IsMatch(id, @"^[A-Za-z0-9._-]{1,128}$", RegexOptions.CultureInvariant))
            {
                throw new InvalidDataException("Identifiant OSV invalide.");
            }

            var summary = value.TryGetProperty("summary", out var summaryElement)
                && summaryElement.ValueKind == JsonValueKind.String
                ? summaryElement.GetString()!
                : "Avis de sécurité publié.";
            if (summary.Length > 512)
            {
                summary = summary[..512];
            }

            advisories.Add(new(id, summary, new Uri($"https://osv.dev/vulnerability/{id}")));
        }

        return advisories;
    }

    private static Uri RegistryUri(PackageEcosystem ecosystem, string name)
    {
        var escaped = Uri.EscapeDataString(name);
        return ecosystem switch
        {
            PackageEcosystem.NuGet => new($"https://api.nuget.org/v3-flatcontainer/{escaped.ToLowerInvariant()}/index.json"),
            PackageEcosystem.Npm => new($"https://registry.npmjs.org/{escaped}"),
            PackageEcosystem.Python => new($"https://pypi.org/pypi/{escaped}/json"),
            PackageEcosystem.Cargo => new($"https://crates.io/api/v1/crates/{escaped}"),
            _ => throw new ArgumentOutOfRangeException(nameof(ecosystem))
        };
    }

    private static void RequireOfficialHttps(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps
            || uri.Host is not ("api.nuget.org" or "registry.npmjs.org" or "pypi.org" or "crates.io" or "api.osv.dev")
            || !uri.IsDefaultPort)
        {
            throw new HttpRequestException("Seuls les registres officiels HTTPS sont autorisés.");
        }
    }

    private static string OsvEcosystem(PackageEcosystem ecosystem) => ecosystem switch
    {
        PackageEcosystem.NuGet => "NuGet",
        PackageEcosystem.Npm => "npm",
        PackageEcosystem.Python => "PyPI",
        PackageEcosystem.Cargo => "crates.io",
        _ => throw new ArgumentOutOfRangeException(nameof(ecosystem))
    };

    private static bool IsValidPackageName(PackageEcosystem ecosystem, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 214 || name.Any(char.IsControl))
        {
            return false;
        }

        return ecosystem switch
        {
            PackageEcosystem.NuGet => Regex.IsMatch(name, @"^[A-Za-z0-9._-]{1,100}$", RegexOptions.CultureInvariant),
            PackageEcosystem.Npm => Regex.IsMatch(name,
                @"^(?:@[A-Za-z0-9._~-]+/)?[A-Za-z0-9._~-]+$", RegexOptions.CultureInvariant),
            PackageEcosystem.Python => Regex.IsMatch(name, @"^[A-Za-z0-9._-]{1,200}$", RegexOptions.CultureInvariant),
            PackageEcosystem.Cargo => Regex.IsMatch(name, @"^[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant),
            _ => false
        };
    }

    private static void AddStable(List<string> versions, string value, PackageEcosystem ecosystem)
    {
        if (DependencyUpdatePolicy.TryParseStableVersion(value, out var normalized)
            && (ecosystem is not (PackageEcosystem.Npm or PackageEcosystem.Cargo)
                || value.Count(character => character == '.') == 2)
            && string.Equals(value, normalized, StringComparison.Ordinal))
        {
            versions.Add(value);
        }
    }

    private static void ValidateJson(JsonElement element)
    {
        var count = 0;
        ValidateJson(element, ref count);
    }

    private static void ValidateJson(JsonElement element, ref int count)
    {
        if (++count > 100_000)
        {
            throw new InvalidDataException("La réponse du registre contient trop d’éléments.");
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw new InvalidDataException("La réponse du registre contient des clés JSON dupliquées.");
                }

                ValidateJson(property.Value, ref count);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                ValidateJson(item, ref count);
            }
        }
    }

    private static bool IsRequestFailure(Exception exception) => exception is HttpRequestException
        or TaskCanceledException or IOException or InvalidDataException or JsonException or ArgumentException;

    private static JsonElement GetProperty(JsonElement element, string propertyName, JsonValueKind kind)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var value)
            || value.ValueKind != kind)
        {
            throw new InvalidDataException("Métadonnées du registre invalides.");
        }

        return value;
    }

    private static PackageRegistryCheck Unverified(string notice) => new(
        PackageRegistryStatus.Unverified, "", [], new(DependencyUpdateStatus.Unverified, null, null, notice),
        PackageAdvisoryStatus.Unverified, "https://api.osv.dev", [], notice);

    public void Dispose() => client.Dispose();
}
