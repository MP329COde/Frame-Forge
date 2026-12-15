using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

/// <summary>Lance un vecteur validé avec un exécutable et des arguments séparés ; jamais de chaîne shell assemblée.</summary>
public sealed class LocalInstallProcessRunner : IInstallProcessRunner
{
    private const int MaximumLineCharacters = ToolInstallEngine.MaximumLineLength;
    private const int MaximumLines = 20_000;

    public async Task<InstallProcessResult> RunAsync(InstallProcessRequest request, Action<string> onOutputLine, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(onOutputLine);
        var startInfo = new ProcessStartInfo
        {
            FileName = ResolveExecutable(request.Vector.Executable),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        foreach (var argument in request.Vector.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        ChildProcessEnvironment.Apply(startInfo);
        startInfo.Environment["NO_COLOR"] = "1";
        startInfo.Environment["HOMEBREW_NO_ANALYTICS"] = "1";
        startInfo.Environment["HOMEBREW_NO_ENV_HINTS"] = "1";
        startInfo.Environment["NONINTERACTIVE"] = "1";
        foreach (var (name, value) in request.Vector.Environment)
        {
            startInfo.Environment[name] = value;
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new InstallProcessResult(false, null, false, "Le processus n'a pas démarré.");
            }
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            return new InstallProcessResult(false, null, false, $"Exécutable introuvable ou non exécutable : {Path.GetFileName(startInfo.FileName)}.");
        }

        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(request.Timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var lines = 0;
        var gate = new object();
        async Task Pump(StreamReader reader)
        {
            try
            {
                while (await reader.ReadLineAsync(linked.Token) is { } line)
                {
                    lock (gate)
                    {
                        if (lines++ >= MaximumLines)
                        {
                            continue;
                        }
                    }

                    onOutputLine(line.Length <= MaximumLineCharacters ? line : line[..MaximumLineCharacters] + "…");
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        var pumps = Task.WhenAll(Pump(process.StandardOutput), Pump(process.StandardError));
        try
        {
            await process.WaitForExitAsync(linked.Token);
            await pumps;
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            await pumps;
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new InstallProcessResult(true, null, true, string.Empty);
        }

        return new InstallProcessResult(true, process.ExitCode, false, string.Empty);
    }

    internal static string ResolveExecutable(string executable)
    {
        if (Path.IsPathFullyQualified(executable))
        {
            return executable;
        }

        var directories = new List<string>();
        if (executable == "brew")
        {
            directories.AddRange(["/opt/homebrew/bin", "/usr/local/bin", "/home/linuxbrew/.linuxbrew/bin"]);
        }
        else if (executable == "bash")
        {
            directories.AddRange(["/bin", "/usr/bin"]);
        }
        else if (executable == "powershell" && OperatingSystem.IsWindows())
        {
            directories.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0"));
        }

        directories.AddRange((Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(Path.IsPathFullyQualified));
        var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat" } : new[] { string.Empty };
        foreach (var directory in directories)
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(directory, executable + extension);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return executable;
    }
}

/// <summary>Téléchargement HTTPS sans cookies ; redirections suivies à la main vers des hôtes officiels uniquement, taille bornée.</summary>
public sealed class HttpInstallDownloader : IInstallDownloader
{
    private const int MaximumRedirects = 5;
    private readonly HttpClient client;

    public HttpInstallDownloader()
        : this(new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromMinutes(5) })
    {
    }

    public HttpInstallDownloader(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        this.client = client;
    }

    public async Task<byte[]> DownloadAsync(Uri url, long maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        var current = url;
        for (var hop = 0; hop <= MaximumRedirects; hop++)
        {
            if (current.Scheme != Uri.UriSchemeHttps || !IsOfficialHost(current.Host))
            {
                throw new HttpRequestException($"Hôte de téléchargement non autorisé : {current.Host}.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd("FrameForge-Setup");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                continue;
            }

            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > maximumBytes)
            {
                throw new InvalidDataException("Le fichier dépasse la taille maximale autorisée.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > maximumBytes)
                {
                    throw new InvalidDataException("Le fichier dépasse la taille maximale autorisée.");
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }

        throw new HttpRequestException("Trop de redirections.");
    }

    private static bool IsOfficialHost(string host) =>
        ToolchainCatalog.AllowedDownloadHosts.Contains(host)
        || host.EndsWith(".githubusercontent.com", StringComparison.Ordinal)
        || host.EndsWith(".dotnet.microsoft.com", StringComparison.Ordinal)
        || host.EndsWith(".astral.sh", StringComparison.Ordinal);
}

/// <summary>Journal local JSON Lines, ajout seul, sans télémétrie. Dossier : données locales de FrameForge.</summary>
public sealed class FileInstallJournal : IInstallJournal
{
    private const long MaximumBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly string filePath;
    private readonly object gate = new();

    public FileInstallJournal(string? filePath = null)
    {
        this.filePath = Path.GetFullPath(filePath ?? DefaultPath());
    }

    public string FilePath => filePath;

    public static string DefaultPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameForge", "setup-journal.jsonl");

    public void Append(InstallJournalEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            if (File.Exists(filePath) && new FileInfo(filePath).Length > MaximumBytes)
            {
                return;
            }

            File.AppendAllText(filePath, JsonSerializer.Serialize(entry, Options) + "\n", new UTF8Encoding(false));
        }
    }
}
