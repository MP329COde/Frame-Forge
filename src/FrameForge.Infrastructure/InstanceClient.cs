using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record InstanceDocument(string Kind, string Id, string Version, long Revision, JsonElement Document);
public sealed record InstanceState(string Url, string SecretId, long Cursor, IReadOnlyList<InstanceDocument> Documents);
public sealed record InstanceStatus(string Url, long Cursor, int Documents);
public sealed record InstanceLoginResult(bool PreviousSecretCleanupFailed);
public sealed class InstanceLoginRollbackException()
    : IOException("Connexion non enregistrée ; la nouvelle clé n’a pas pu être retirée du trousseau.");
internal sealed record InstanceChange(long Sequence, string Kind, string Id, string Version, long Revision, bool Deleted, JsonElement? Document);
internal sealed record InstancePage(long NextCursor, long UpperBound, bool HasMore, IReadOnlyList<InstanceChange> Changes);

public sealed class InstanceClient
{
    private const int MaxPageBytes = 262_144;
    private const int MaxCacheBytes = 16 * 1024 * 1024;
    private const int MaxDocuments = 5000;
    private const int MaxPagesPerSync = 1000;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 32
    };
    private readonly ISecretStore secrets;
    private readonly HttpClient http;
    private readonly string path;

    public InstanceClient(ISecretStore secrets, HttpClient http, string path)
    {
        this.secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        this.http = http ?? throw new ArgumentNullException(nameof(http));
        this.path = Path.GetFullPath(path);
    }

    public static InstanceClient CreateDefault()
    {
        ISecretStore secrets = OperatingSystem.IsMacOS() ? new MacOSKeychainSecretStore()
            : OperatingSystem.IsWindows() ? new WindowsCredentialSecretStore()
            : OperatingSystem.IsLinux() ? new LinuxSecretServiceSecretStore()
            : throw new PlatformNotSupportedException("Aucun trousseau natif disponible.");
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
        return new InstanceClient(secrets, new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) },
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameForge", "instance.json"));
    }

    public static Uri ValidateUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > 2048 || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.Host) && uri.Host.EndsWith('.'))
        {
            throw new ArgumentException("URL invalide : HTTPS obligatoire sauf sur la boucle locale, sans identifiants, requête ni fragment.");
        }
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    public async Task<InstanceLoginResult> LoginAsync(string url, string key, CancellationToken cancellationToken = default)
    {
        var uri = ValidateUrl(url);
        ValidateKey(key);
        using var lease = AcquireLease();
        var previous = await LoadAsync(cancellationToken);
        await VerifyAsync(uri, key, cancellationToken);
        var secretId = "instance-" + Guid.NewGuid().ToString("N");
        await secrets.SetAsync(secretId, key, cancellationToken);
        try
        {
            var state = previous is not null && previous.Url == uri.AbsoluteUri
                ? previous with { SecretId = secretId }
                : new InstanceState(uri.AbsoluteUri, secretId, 0, []);
            await SaveAsync(state, cancellationToken);
        }
        catch
        {
            try
            {
                await secrets.DeleteAsync(secretId, CancellationToken.None);
            }
            catch (Exception)
            {
                throw new InstanceLoginRollbackException();
            }
            throw;
        }
        if (previous is not null)
        {
            try
            {
                await secrets.DeleteAsync(previous.SecretId, CancellationToken.None);
            }
            catch (Exception)
            {
                return new InstanceLoginResult(PreviousSecretCleanupFailed: true);
            }
        }
        return new InstanceLoginResult(PreviousSecretCleanupFailed: false);
    }

    public async Task<InstanceStatus?> StatusAsync(bool testConnection = false, CancellationToken cancellationToken = default)
    {
        using var lease = AcquireLease();
        var state = await LoadAsync(cancellationToken);
        if (state is null) return null;
        if (testConnection)
        {
            var key = await GetKeyAsync(state, cancellationToken);
            await VerifyAsync(ValidateUrl(state.Url), key, cancellationToken);
        }
        return new(state.Url, state.Cursor, state.Documents.Count);
    }

    public Task<RemoteRecipeCache> ReadRecipeCacheAsync(CancellationToken cancellationToken = default) =>
        WithRecipeCacheAsync(cache => Task.FromResult(cache), cancellationToken);

    internal async Task<T> WithRecipeCacheAsync<T>(
        Func<RemoteRecipeCache, Task<T>> action, CancellationToken cancellationToken = default)
    {
        using var lease = AcquireLease();
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw InvalidResponse();
        await using var stream = SafeLocalFile.OpenRead(path);
        if (stream.Length is <= 0 or > MaxCacheBytes) throw InvalidResponse();
        var bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        if (stream.ReadByte() != -1) throw InvalidResponse();
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        RemoteRecipePolicy.RejectDuplicateProperties(document.RootElement);
        var state = document.Deserialize<InstanceState>(new JsonSerializerOptions(JsonOptions)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        }) ?? throw InvalidResponse();
        if (state.Url is null || ValidateUrl(state.Url).AbsoluteUri != state.Url || state.Cursor < 0
            || state.SecretId is null || !Regex.IsMatch(state.SecretId, "\\Ainstance-[a-f0-9]{32}\\z")
            || state.Documents is null || state.Documents.Count > MaxDocuments
            || state.Documents.Any(item => item is null || item.Kind is not ("recipes" or "templates")
                || !IsIdentifier(item.Id) || string.IsNullOrWhiteSpace(item.Version) || item.Version.Length > 64
                || item.Revision <= 0 || item.Document.ValueKind != JsonValueKind.Object)
            || state.Documents.Select(item => (item.Kind, item.Id)).Distinct().Count() != state.Documents.Count)
            throw InvalidResponse();
        return await action(new RemoteRecipeCache(state.Url, state.Cursor, RemoteRecipePolicy.Hash(bytes),
            state.Documents.Select(item => item with { Document = item.Document.Clone() }).ToArray()));
    }

    public async Task<InstanceStatus> SyncAsync(CancellationToken cancellationToken = default)
    {
        using var lease = AcquireLease();
        var state = await LoadAsync(cancellationToken) ?? throw new InvalidOperationException("Aucune instance connectée.");
        var uri = ValidateUrl(state.Url);
        var key = await GetKeyAsync(state, cancellationToken);
        await VerifyAsync(uri, key, cancellationToken);
        long? upper = null;
        for (var pageNumber = 0; pageNumber < MaxPagesPerSync; pageNumber++)
        {
            var query = $"api/v1/sync?after={state.Cursor}&limit=100" + (upper is null ? "" : $"&until={upper.Value}");
            using var response = await SendAsync(uri, query, key, cancellationToken);
            EnsureSuccess(response);
            var bytes = await ReadLimitedAsync(response, MaxPageBytes, cancellationToken);
            var page = JsonSerializer.Deserialize<InstancePage>(bytes, JsonOptions) ?? throw InvalidResponse();
            if (page.Changes is null || page.Changes.Count > 100 || page.UpperBound < state.Cursor
                || (upper is not null && page.UpperBound != upper) || page.NextCursor < state.Cursor
                || page.NextCursor > page.UpperBound || (page.HasMore && page.NextCursor == state.Cursor)
                || (!page.HasMore && page.NextCursor != page.UpperBound)) throw InvalidResponse();
            upper = page.UpperBound;
            var documents = state.Documents.ToDictionary(d => (d.Kind, d.Id));
            var sequence = state.Cursor;
            foreach (var change in page.Changes)
            {
                if (change is null || change.Sequence <= sequence || change.Sequence > page.NextCursor
                    || (change.Kind != "recipes" && change.Kind != "templates")
                    || !IsIdentifier(change.Id) || string.IsNullOrWhiteSpace(change.Version) || change.Version.Length > 64
                    || change.Revision <= 0 || (change.Deleted ? change.Document is not null : change.Document?.ValueKind != JsonValueKind.Object))
                    throw InvalidResponse();
                sequence = change.Sequence;
                if (change.Deleted) documents.Remove((change.Kind, change.Id));
                else documents[(change.Kind, change.Id)] = new(change.Kind, change.Id, change.Version, change.Revision, change.Document!.Value.Clone());
            }
            if (page.Changes.Count > 0 && sequence != page.NextCursor) throw InvalidResponse();
            if (documents.Count > MaxDocuments) throw new InvalidOperationException("Cache d’instance trop volumineux.");
            state = state with { Cursor = page.NextCursor, Documents = documents.Values.ToArray() };
            await SaveAsync(state, cancellationToken);
            if (!page.HasMore) return new(state.Url, state.Cursor, state.Documents.Count);
        }
        throw new InvalidOperationException("Limite de pages atteinte ; relancez la synchronisation pour continuer.");
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        using var lease = AcquireLease();
        var state = await LoadAsync(cancellationToken);
        if (state is null) return;
        await secrets.DeleteAsync(state.SecretId, cancellationToken);
        File.Delete(path);
    }

    private async Task VerifyAsync(Uri uri, string key, CancellationToken cancellationToken)
    {
        // Public read endpoints ignore credentials, so a successful response alone proves nothing.
        using var probe = await SendAsync(uri, "api/v1/sync?after=0&limit=1", "frameforge-invalid-" + Guid.NewGuid().ToString("N"), cancellationToken);
        if (probe.StatusCode != HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("Authentification invérifiable : activez RequireApiKey sur le serveur.");
        using var response = await SendAsync(uri, "api/v1/sync?after=0&limit=1", key, cancellationToken);
        EnsureSuccess(response);
        var bytes = await ReadLimitedAsync(response, MaxPageBytes, cancellationToken);
        var page = JsonSerializer.Deserialize<InstancePage>(bytes, JsonOptions);
        if (page?.Changes is null || page.NextCursor < 0 || page.UpperBound < page.NextCursor) throw InvalidResponse();
    }

    private async Task<HttpResponseMessage> SendAsync(Uri uri, string relative, string key, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(uri, relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Réponse de l’instance refusée (HTTP {(int)response.StatusCode}).");
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, int limit, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > limit) throw InvalidResponse();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var count = await stream.ReadAsync(chunk, timeout.Token);
            if (count == 0) break;
            if (buffer.Length + count > limit) throw InvalidResponse();
            buffer.Write(chunk, 0, count);
        }
        return buffer.ToArray();
    }

    private async Task<string> GetKeyAsync(InstanceState state, CancellationToken token)
    {
        var key = await secrets.GetAsync(state.SecretId, token) ?? throw new InvalidOperationException("Clé absente du trousseau ; reconnectez-vous.");
        ValidateKey(key);
        return key;
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 1024 || key.Any(c => c < 33 || c > 126))
            throw new ArgumentException("Clé invalide : utilisez une clé ASCII sans espaces (1 à 1024 caractères).");
    }

    private static bool IsIdentifier(string id) => id is { Length: > 0 and <= 64 }
        && Regex.IsMatch(id, "\\A[a-z0-9]+(?:-[a-z0-9]+)*\\z", RegexOptions.CultureInvariant);
    private static InvalidOperationException InvalidResponse() => new("Réponse ou cache d’instance invalide ou trop volumineux.");

    private IDisposable AcquireLease()
    {
        var directory = Path.GetDirectoryName(path)!;
        ValidateDirectoryComponents(directory);
        Directory.CreateDirectory(directory);
        ValidateDirectoryComponents(directory);
        return InstanceLease.Open(path + ".lock");
    }

    private static void ValidateDirectoryComponents(string directory)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            if (current.LinkTarget is not null
                || (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0))
                throw new IOException("Un dossier de l’instance est un lien symbolique.");
        }
    }

    private async Task<InstanceState?> LoadAsync(CancellationToken token)
    {
        if (!File.Exists(path)) return null;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Cache d’instance invalide.");
        await using var stream = SafeLocalFile.OpenRead(path);
        if (stream.Length > MaxCacheBytes) throw InvalidResponse();
        var state = await JsonSerializer.DeserializeAsync<InstanceState>(stream, JsonOptions, token) ?? throw InvalidResponse();
        if (state.Url is null || state.SecretId is null || !Regex.IsMatch(state.SecretId, "\\Ainstance-[a-f0-9]{32}\\z")
            || state.Cursor < 0 || state.Documents is null || state.Documents.Count > MaxDocuments) throw InvalidResponse();
        ValidateUrl(state.Url);
        return state;
    }

    private async Task SaveAsync(InstanceState state, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
        if (bytes.Length > MaxCacheBytes) throw new InvalidOperationException("Cache d’instance trop volumineux.");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".new";
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous
            };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var stream = new FileStream(temporary, options))
            {
                await stream.WriteAsync(bytes, token);
                await stream.FlushAsync(token);
            }
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Cache d’instance invalide.");
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
