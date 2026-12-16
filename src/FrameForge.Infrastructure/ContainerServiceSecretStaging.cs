using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FrameForge.Infrastructure;

/// <summary>
/// Dépôt temporaire d'un secret destiné à être monté en lecture seule dans un conteneur : dossier 0700 propre à
/// l'opération, fichier 0600 créé exclusivement, écrasé puis supprimé dès que le service a consommé son contenu.
/// Le contenu n'est jamais placé dans des arguments de processus ni dans la configuration du conteneur.
/// </summary>
internal sealed class ContainerServiceSecretStaging : IDisposable
{
    internal const UnixFileMode DirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    internal const UnixFileMode FileMode600 = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const string DirectoryPrefix = "ffsvc-";

    private readonly string directory;
    private bool removed;

    private ContainerServiceSecretStaging(string directory, string filePath)
    {
        this.directory = directory;
        FilePath = filePath;
    }

    /// <summary>Chemin absolu du fichier, sans caractère pouvant altérer une option de montage Docker.</summary>
    public string FilePath { get; }

    public static bool IsAcceptableSource(string path) =>
        path.Length is > 0 and <= 1024
        && !path.Contains("..", StringComparison.Ordinal)
        && !path.Contains("//", StringComparison.Ordinal)
        && Regex.IsMatch(path, @"\A/[A-Za-z0-9._+/-]+/" + DirectoryPrefix + @"[0-9a-f]{32}/(secret|redis\.conf)\z",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static ContainerServiceSecretStaging Create(string? root, string fileName, string content)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Le dépôt de secret par fichier 0600 n'est pas pris en charge sous Windows.");
        }

        var baseDirectory = Path.GetFullPath(root ?? Path.GetTempPath());
        if (!Directory.Exists(baseDirectory))
        {
            throw new InvalidOperationException("Dossier temporaire local indisponible.");
        }

        var directory = Path.Combine(baseDirectory, DirectoryPrefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)));
        var filePath = Path.Combine(directory, fileName);
        if (!IsAcceptableSource(filePath))
        {
            throw new InvalidOperationException("Le dossier temporaire local contient des caractères non pris en charge pour un montage Docker.");
        }

        var staging = new ContainerServiceSecretStaging(directory, filePath);
        try
        {
            Directory.CreateDirectory(directory, DirectoryMode);
            if (File.GetUnixFileMode(directory) != DirectoryMode)
            {
                throw new InvalidOperationException("Permissions du dossier de secret temporaire non conformes (0700).");
            }

            var options = new FileStreamOptions
            {
                Mode = System.IO.FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = FileMode600
            };
            using (var stream = new FileStream(filePath, options))
            {
                var bytes = new UTF8Encoding(false).GetBytes(content);
                try
                {
                    stream.Write(bytes);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }

            if (File.GetUnixFileMode(filePath) != FileMode600)
            {
                throw new InvalidOperationException("Permissions du fichier de secret temporaire non conformes (0600).");
            }

            return staging;
        }
        catch
        {
            staging.TryRemove();
            throw;
        }
    }

    /// <summary>Écrase puis supprime le fichier et son dossier ; échoue explicitement si une trace subsiste.</summary>
    public void Remove()
    {
        if (removed)
        {
            return;
        }

        if (File.Exists(FilePath))
        {
            var length = new FileInfo(FilePath).Length;
            using (var stream = new FileStream(FilePath, System.IO.FileMode.Open, FileAccess.Write, FileShare.None))
            {
                stream.Write(new byte[length]);
                stream.Flush(true);
            }

            File.Delete(FilePath);
        }

        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, false);
        }

        removed = true;
    }

    public bool TryRemove()
    {
        try
        {
            Remove();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose() => TryRemove();
}
