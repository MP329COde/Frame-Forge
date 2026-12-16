using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FrameForge.Infrastructure;

public interface IContainerServiceIdentityStore
{
    public string? Read();
    public string Create();
}

public sealed class ContainerServiceIdentityStore : IContainerServiceIdentityStore
{
    private readonly string directory;
    private readonly string path;

    public ContainerServiceIdentityStore(string? profileDirectory = null)
    {
        if (profileDirectory is null)
        {
            directory = FrameForgePaths.DataDirectory;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(profileDirectory) || !Path.IsPathFullyQualified(profileDirectory))
            {
                throw new InvalidOperationException("Profil utilisateur local indisponible.");
            }

            directory = Path.Combine(Path.GetFullPath(profileDirectory), "FrameForge");
        }

        path = Path.Combine(directory, "service-owner-v2");
    }

    public string? Read()
    {
        ValidateDirectoryComponents();
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var file = new FileInfo(path);
        if (file.LinkTarget is not null
            || (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0))
        {
            throw new InvalidOperationException("Lien symbolique refusé pour l'identité locale de service.");
        }

        if (!file.Exists)
        {
            return null;
        }

        using var stream = SafeLocalFile.OpenRead(path);
        if (stream.Length != 32)
        {
            throw new InvalidOperationException("Identité locale de service invalide ; opération refusée.");
        }

        using var reader = new StreamReader(stream, Encoding.ASCII);
        var value = reader.ReadToEnd();
        return IsValid(value) ? value : throw new InvalidOperationException("Identité locale de service invalide ; opération refusée.");
    }

    public string Create()
    {
        var existing = Read();
        if (existing is not null)
        {
            return existing;
        }

        ValidateDirectoryComponents();
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        ValidateDirectoryComponents();
        var value = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using var stream = new FileStream(path, options);
            stream.Write(Encoding.ASCII.GetBytes(value));
            stream.Flush(flushToDisk: true);
            return value;
        }
        catch (IOException) when (File.Exists(path))
        {
            return Read() ?? throw new InvalidOperationException("Identité locale de service indisponible.");
        }
    }

    internal static bool IsValid(string value) =>
        Regex.IsMatch(value, @"\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private void ValidateDirectoryComponents()
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            if (current.LinkTarget is not null
                || (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                throw new InvalidOperationException("Lien symbolique refusé pour l'identité locale de service.");
            }
        }
    }
}
