using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FrameForge.Infrastructure;

public enum ProjectEnvironmentStatus
{
    Success,
    Missing,
    Invalid,
    Unavailable
}

public sealed record ProjectEnvironmentResult(ProjectEnvironmentStatus Status, IReadOnlyList<string> Keys);

public static class LocalProjectEnvironmentReader
{
    private const int MaximumBytes = 65_536;
    private const int MaximumLines = 1_000;

    public static ProjectEnvironmentResult Read(string projectDirectory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(projectDirectory) || !Path.IsPathFullyQualified(projectDirectory))
            {
                return Result(ProjectEnvironmentStatus.Unavailable);
            }

            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDirectory));
            for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0
                    || (directory.Attributes & FileAttributes.Directory) == 0)
                {
                    return Result(ProjectEnvironmentStatus.Unavailable);
                }
            }

            var filePath = GenerationPathGuard.ResolveContainedPath(root, ".env");
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(filePath);
            }
            catch (FileNotFoundException)
            {
                return Result(ProjectEnvironmentStatus.Missing);
            }

            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0)
            {
                return Result(ProjectEnvironmentStatus.Unavailable);
            }

            using var stream = OpenRead(root, filePath);
            if (!stream.CanSeek || stream.Length > MaximumBytes)
            {
                return Result(ProjectEnvironmentStatus.Invalid);
            }

            var bytes = new byte[MaximumBytes + 1];
            var count = 0;
            while (count < bytes.Length)
            {
                var read = stream.Read(bytes, count, bytes.Length - count);
                if (read == 0)
                {
                    break;
                }

                count += read;
            }

            if (count > MaximumBytes)
            {
                return Result(ProjectEnvironmentStatus.Invalid);
            }

            var text = new UTF8Encoding(false, true).GetString(bytes, 0, count);
            if (text.StartsWith('\uFEFF'))
            {
                text = text[1..];
            }

            var lines = text.Split('\n');
            if (lines.Length - (text.EndsWith('\n') ? 1 : 0) > MaximumLines)
            {
                return Result(ProjectEnvironmentStatus.Invalid);
            }

            var keys = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                if (line.StartsWith("export ", StringComparison.Ordinal))
                {
                    line = line[7..].TrimStart();
                }

                var separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    return Result(ProjectEnvironmentStatus.Invalid);
                }

                var key = line[..separator].Trim();
                var value = line[(separator + 1)..].Trim();
                if (!IsKey(key) || !IsValue(value) || !seen.Add(key))
                {
                    return Result(ProjectEnvironmentStatus.Invalid);
                }

                keys.Add(key);
            }

            return new ProjectEnvironmentResult(ProjectEnvironmentStatus.Success, keys);
        }
        catch (DecoderFallbackException)
        {
            return Result(ProjectEnvironmentStatus.Invalid);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or System.Security.SecurityException)
        {
            return Result(ProjectEnvironmentStatus.Unavailable);
        }
    }

    private static ProjectEnvironmentResult Result(ProjectEnvironmentStatus status) => new(status, []);

    private static FileStream OpenRead(string root, string path)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return File.OpenRead(path);
        }

        // Walk from the filesystem root with directory handles so a swapped ancestor is not followed.
        var noFollow = OperatingSystem.IsMacOS() ? 0x100 : 0x20000;
        var nonBlocking = OperatingSystem.IsMacOS() ? 0x4 : 0x800;
        var directoryOnly = OperatingSystem.IsMacOS() ? 0x100000 : 0x10000;
        var filesystemRoot = Path.GetPathRoot(root)!;
        var descriptor = Open(filesystemRoot, noFollow | directoryOnly);
        if (descriptor < 0)
        {
            throw new IOException("Impossible d’ouvrir le fichier.");
        }

        var directoryHandle = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
        try
        {
            var relative = Path.GetRelativePath(filesystemRoot, root);
            foreach (var component in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                if (component == ".")
                {
                    continue;
                }

                descriptor = OpenAt(directoryHandle, component, noFollow | directoryOnly);
                if (descriptor < 0)
                {
                    throw new IOException("Impossible d’ouvrir le dossier.");
                }

                var next = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
                directoryHandle.Dispose();
                directoryHandle = next;
            }

            descriptor = OpenAt(directoryHandle, ".env", noFollow | nonBlocking);
            if (descriptor < 0)
            {
                throw new IOException("Impossible d’ouvrir le fichier.");
            }

            var fileHandle = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
            try
            {
                return new FileStream(fileHandle, FileAccess.Read);
            }
            catch
            {
                fileHandle.Dispose();
                throw;
            }
        }
        finally
        {
            directoryHandle.Dispose();
        }
    }

    [DllImport("libc", EntryPoint = "open", ExactSpelling = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "openat", ExactSpelling = true)]
    private static extern int OpenAt(SafeFileHandle directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    private static bool IsKey(string key) =>
        key.Length > 0 && (char.IsAsciiLetter(key[0]) || key[0] == '_')
        && key.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private static bool IsValue(string value)
    {
        if (value.Any(char.IsControl))
        {
            return false;
        }

        if (value.Length == 0 || (value[0] != '\'' && value[0] != '"'))
        {
            return !value.Contains('\'') && !value.Contains('"');
        }

        var quote = value[0];
        var escaped = false;
        for (var index = 1; index < value.Length; index++)
        {
            if (quote == '"' && value[index] == '\\' && !escaped)
            {
                escaped = true;
                continue;
            }

            if (value[index] == quote && !escaped)
            {
                var remainder = value[(index + 1)..].TrimStart();
                return remainder.Length == 0 || remainder.StartsWith('#');
            }

            escaped = false;
        }

        return false;
    }
}
