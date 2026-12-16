using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace FrameForge.Infrastructure;

public sealed record RuntimePinPlan(
    string ProjectDirectory,
    RuntimeManager Manager,
    string Version,
    string FilePath,
    string FileName,
    string Contents,
    string? ExistingSha256,
    bool IsNoOp,
    string? ExistingContents = null,
    UnixFileMode? ExistingUnixMode = null);

public sealed record RuntimePinResult(string FilePath, string Sha256, bool Changed);

public sealed class RuntimePinService
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private const string NumericVersion = @"(?:0|[1-9][0-9]{0,8})\.(?:0|[1-9][0-9]{0,8})\.(?:0|[1-9][0-9]{0,8})";
    private const string RustTargets = @"(?:aarch64-apple-darwin|x86_64-apple-darwin|aarch64-unknown-linux-gnu|x86_64-unknown-linux-gnu|x86_64-unknown-linux-musl|aarch64-unknown-linux-musl|x86_64-pc-windows-msvc|aarch64-pc-windows-msvc|i686-pc-windows-msvc)";
    private const int MaximumPinFileBytes = 64 * 1024;
    private const int WindowsFileShareRead = 0x1;
    private const int WindowsOpenExisting = 3;
    private const int WindowsOpenReparsePoint = 0x00200000;
    private const int WindowsDiskFileType = 1;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex TomlChannelPattern = new(
        "^(?<prefix>\\s*channel\\s*=\\s*)(?<quote>[\\\"'])(?<value>[^\\\"'\\\\]*)(\\k<quote>)(?<suffix>\\s*(?:#.*)?)$",
        RegexOptions.CultureInvariant,
        RegexTimeout);
    private readonly Action<string, string, bool> publish;

    public RuntimePinService()
        : this(static (source, destination, overwrite) => File.Move(source, destination, overwrite))
    {
    }

    internal RuntimePinService(Action<string, string, bool> publish)
    {
        ArgumentNullException.ThrowIfNull(publish);
        this.publish = publish;
    }
    private static readonly Regex TomlKeyPattern = new(
        @"^\s*(?<key>[A-Za-z0-9_-]+)\s*=",
        RegexOptions.CultureInvariant,
        RegexTimeout);

    public RuntimePinPlan Plan(string projectDirectory, RuntimeManager manager, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        if (!Enum.IsDefined(manager))
        {
            throw new ArgumentOutOfRangeException(nameof(manager));
        }

        EnsureLocalProjectPath(projectDirectory);
        var fullProjectDirectory = Path.GetFullPath(projectDirectory);
        EnsureNoLinkedPath(fullProjectDirectory);
        if (!Directory.Exists(fullProjectDirectory))
        {
            throw new DirectoryNotFoundException("Le dossier de projet sélectionné n'existe pas.");
        }

        _ = LocalRuntimeManager.Resolve(new RuntimeOperation(manager, RuntimeAction.Install, version));

        var names = GetRecognizedFileNames(manager);
        foreach (var name in names)
        {
            EnsureNoLinkedPath(Path.Combine(fullProjectDirectory, name));
        }

        var existing = names
            .Select(name => Path.Combine(fullProjectDirectory, name))
            .Where(File.Exists)
            .ToArray();
        var existingSnapshots = existing.Select(ReadFileSnapshot).ToArray();
        if (existing.Length > 1)
        {
            throw new InvalidOperationException("Plusieurs fichiers de version reconnus sont présents ; aucun ne sera choisi automatiquement.");
        }

        var filePath = existing.SingleOrDefault() ?? Path.Combine(fullProjectDirectory, names[0]);
        EnsureNoLinkedPath(filePath);
        var existingSnapshot = existingSnapshots.SingleOrDefault();
        var contents = GetContents(
            manager,
            version,
            string.Equals(Path.GetFileName(filePath), "rust-toolchain.toml", StringComparison.Ordinal)
                ? existingSnapshot?.Text
                : null);
        var existingHash = existingSnapshot?.Sha256;
        var isNoOp = existingSnapshot is not null
            && string.Equals(existingSnapshot.Text, contents, StringComparison.Ordinal);

        return new RuntimePinPlan(
            fullProjectDirectory,
            manager,
            version,
            filePath,
            Path.GetFileName(filePath),
            contents,
            existingHash,
            isNoOp,
            existingSnapshot?.Text,
            existingSnapshot?.UnixMode);
    }

    public RuntimePinResult Apply(RuntimePinPlan plan, string? expectedSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!Enum.IsDefined(plan.Manager))
        {
            throw new ArgumentException("Le plan d'épinglage n'est pas valide.", nameof(plan));
        }

        EnsureLocalProjectPath(plan.ProjectDirectory);
        var allowedPath = GetRecognizedFileNames(plan.Manager)
            .Select(name => Path.Combine(Path.GetFullPath(plan.ProjectDirectory), name))
            .FirstOrDefault(path => string.Equals(path, Path.GetFullPath(plan.FilePath), StringComparison.Ordinal));
        if (allowedPath is null
            || (plan.ExistingSha256 is null) != (plan.ExistingContents is null)
            || (plan.ExistingSha256 is not null
                && !FixedTimeEquals(
                    plan.ExistingSha256,
                    Convert.ToHexString(SHA256.HashData(StrictUtf8.GetBytes(plan.ExistingContents!)))))
            || (OperatingSystem.IsWindows() && plan.ExistingUnixMode is not null)
            || (!OperatingSystem.IsWindows() && (plan.ExistingSha256 is null) != (plan.ExistingUnixMode is null))
            || !string.Equals(
                plan.Contents,
                GetContents(
                    plan.Manager,
                    plan.Version,
                    string.Equals(plan.FileName, "rust-toolchain.toml", StringComparison.Ordinal)
                        ? plan.ExistingContents
                        : null),
                StringComparison.Ordinal)
            || !string.Equals(Path.GetFileName(allowedPath), plan.FileName, StringComparison.Ordinal))
        {
            throw new ArgumentException("Le plan ne cible pas un fichier de version reconnu avec un contenu validé.", nameof(plan));
        }

        EnsureNoLinkedPath(plan.ProjectDirectory);
        EnsureNoLinkedPath(plan.FilePath);

        if (plan.IsNoOp)
        {
            if (plan.ExistingSha256 is null)
            {
                throw new ArgumentException("Le plan no-op ne contient pas d'empreinte.", nameof(plan));
            }

            var unchanged = ReadFileSnapshot(plan.FilePath);
            if (!FixedTimeEquals(plan.ExistingSha256, unchanged.Sha256)
                || !string.Equals(unchanged.Text, plan.Contents, StringComparison.Ordinal)
                || unchanged.UnixMode != plan.ExistingUnixMode)
            {
                throw new IOException("Le fichier a changé depuis la préparation du plan ; aucun changement effectué.");
            }

            return new RuntimePinResult(plan.FilePath, unchanged.Sha256, false);
        }

        if (plan.ExistingSha256 is null && File.Exists(plan.FilePath))
        {
            throw new IOException("Un fichier est apparu depuis la préparation du plan ; aucun écrasement effectué.");
        }

        if (plan.ExistingSha256 is not null)
        {
            if (!FixedTimeEquals(expectedSha256, plan.ExistingSha256))
            {
                throw new InvalidOperationException("L'écrasement exige --expected-sha256 avec l'empreinte actuelle du fichier.");
            }

            var current = ReadFileSnapshot(plan.FilePath);
            if (!FixedTimeEquals(expectedSha256, current.Sha256)
                || current.UnixMode != plan.ExistingUnixMode)
            {
                throw new InvalidOperationException("Le fichier a changé depuis la préparation du plan ; aucun écrasement effectué.");
            }
        }

        var contents = StrictUtf8.GetBytes(plan.Contents);
        var directory = Path.GetDirectoryName(plan.FilePath)
            ?? throw new IOException("Le dossier du fichier d'épinglage est introuvable.");
        var temporaryPath = Path.Combine(directory, $".frameforge-runtime-pin-{Guid.NewGuid():N}.tmp");
        try
        {
            EnsureNoLinkedPath(temporaryPath);
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                BufferSize = 4096,
                Options = FileOptions.WriteThrough
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var temporary = new FileStream(temporaryPath, options))
            {
                temporary.Write(contents);
                temporary.Flush(flushToDisk: true);
            }

            if (!OperatingSystem.IsWindows() && plan.ExistingUnixMode is { } existingMode)
            {
                File.SetUnixFileMode(temporaryPath, existingMode);
            }

            EnsureNoLinkedPath(plan.ProjectDirectory);
            EnsureNoLinkedPath(plan.FilePath);
            if (plan.ExistingSha256 is not null)
            {
                var current = ReadFileSnapshot(plan.FilePath);
                if (!FixedTimeEquals(expectedSha256, current.Sha256)
                    || current.UnixMode != plan.ExistingUnixMode)
                {
                    throw new InvalidOperationException("Le fichier a changé pendant la confirmation ; aucune modification effectuée.");
                }

                publish(temporaryPath, plan.FilePath, true);
            }
            else
            {
                if (File.Exists(plan.FilePath))
                {
                    throw new IOException("Un fichier est apparu depuis la préparation du plan ; aucun écrasement effectué.");
                }

                publish(temporaryPath, plan.FilePath, false);
            }

            return new RuntimePinResult(plan.FilePath, Convert.ToHexString(SHA256.HashData(contents)), true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public static bool IsSha256(string? value) =>
        value is { Length: 64 }
        && Regex.IsMatch(value, @"\A[0-9A-Fa-f]{64}\z", RegexOptions.CultureInvariant, RegexTimeout);

    private static IReadOnlyList<string> GetRecognizedFileNames(RuntimeManager manager) => manager switch
    {
        RuntimeManager.Fnm => [".nvmrc", ".node-version"],
        RuntimeManager.Uv => [".python-version"],
        RuntimeManager.Rustup => ["rust-toolchain.toml", "rust-toolchain"],
        _ => throw new ArgumentOutOfRangeException(nameof(manager))
    };

    private static string GetContents(RuntimeManager manager, string version, string? existingRustToml = null)
    {
        var pattern = manager switch
        {
            RuntimeManager.Fnm or RuntimeManager.Uv => $@"\A{NumericVersion}\z",
            RuntimeManager.Rustup => $@"\A{NumericVersion}-{RustTargets}\z",
            _ => throw new ArgumentOutOfRangeException(nameof(manager))
        };
        if (!Regex.IsMatch(version, pattern, RegexOptions.CultureInvariant, RegexTimeout))
        {
            throw new ArgumentException("Version exacte ou cible non valide.", nameof(version));
        }

        if (manager != RuntimeManager.Rustup)
        {
            return $"{version}{Environment.NewLine}";
        }

        return existingRustToml is null
            ? $"[toolchain]{Environment.NewLine}channel = \"{version}\"{Environment.NewLine}"
            : UpdateRustToolchainToml(existingRustToml, version);
    }

    private static string UpdateRustToolchainToml(string content, string version)
    {
        var newline = content.Contains("\r\n", StringComparison.Ordinal)
            ? "\r\n"
            : content.Contains('\r') ? "\r" : "\n";
        var lines = content.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        var inToolchainSection = false;
        var sectionFound = false;
        var channelIndex = -1;

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            if (trimmed.StartsWith('['))
            {
                if (!Regex.IsMatch(
                        trimmed,
                        @"\A\[toolchain\]\s*(?:#.*)?\z",
                        RegexOptions.CultureInvariant,
                        RegexTimeout)
                    || sectionFound)
                {
                    throw new InvalidOperationException(
                        "Le fichier rust-toolchain.toml contient des sections complexes ou ambiguës ; il n'a pas été modifié.");
                }

                sectionFound = true;
                inToolchainSection = true;
                continue;
            }

            var keyMatch = TomlKeyPattern.Match(line);
            if (!inToolchainSection
                || !keyMatch.Success
                || keyMatch.Groups["key"].Value is not ("channel" or "components" or "targets" or "profile"))
            {
                throw new InvalidOperationException(
                    "Le fichier rust-toolchain.toml contient des clés ou formes complexes non prises en charge ; il n'a pas été modifié.");
            }

            if (keyMatch.Groups["key"].Value == "channel")
            {
                if (channelIndex >= 0)
                {
                    throw new InvalidOperationException(
                        "Le fichier rust-toolchain.toml contient plusieurs clés channel ; il n'a pas été modifié.");
                }

                var channelMatch = TomlChannelPattern.Match(line);
                if (!channelMatch.Success)
                {
                    throw new InvalidOperationException(
                        "La clé channel de rust-toolchain.toml n'est pas une chaîne simple prise en charge ; le fichier n'a pas été modifié.");
                }

                channelIndex = index;
                lines[index] = channelMatch.Groups["prefix"].Value
                    + channelMatch.Groups["quote"].Value
                    + version
                    + channelMatch.Groups["quote"].Value
                    + channelMatch.Groups["suffix"].Value;
            }
        }

        if (!sectionFound)
        {
            throw new InvalidOperationException(
                "Le fichier rust-toolchain.toml ne contient pas de section [toolchain] reconnue ; il n'a pas été modifié.");
        }

        if (channelIndex < 0)
        {
            var sectionIndex = Array.FindIndex(
                lines,
                line => Regex.IsMatch(
                    line.Trim(),
                    @"\A\[toolchain\]\s*(?:#.*)?\z",
                    RegexOptions.CultureInvariant,
                    RegexTimeout));
            Array.Resize(ref lines, lines.Length + 1);
            Array.Copy(lines, sectionIndex + 1, lines, sectionIndex + 2, lines.Length - sectionIndex - 2);
            lines[sectionIndex + 1] = $"channel = \"{version}\"";
        }

        return string.Join(newline, lines);
    }

    private static FileSnapshot ReadFileSnapshot(string path)
    {
        EnsureNoLinkedPath(path);
        using var stream = OpenSafeRead(path);
        var unixMode = EnsureSingleHardLink(stream);
        if (stream.Length > MaximumPinFileBytes)
        {
            throw new IOException("Le fichier de version dépasse la limite de lecture de 64 Kio.");
        }

        var buffer = new byte[MaximumPinFileBytes + 1];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = stream.Read(buffer, length, buffer.Length - length);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        if (length > MaximumPinFileBytes || stream.Length != length)
        {
            throw new IOException("Le fichier de version a dépassé la limite de lecture ou changé pendant sa lecture.");
        }

        var bytes = buffer.AsSpan(0, length).ToArray();
        return new FileSnapshot(
            StrictUtf8.GetString(bytes),
            Convert.ToHexString(SHA256.HashData(bytes)),
            unixMode);
    }

    private static FileStream OpenSafeRead(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return SafeLocalFile.OpenRead(path);
        }

        var handle = CreateFile(
            path,
            genericRead: 0x80000000,
            share: WindowsFileShareRead,
            IntPtr.Zero,
            creation: WindowsOpenExisting,
            flags: WindowsOpenReparsePoint,
            IntPtr.Zero);
        if (handle.IsInvalid
            || !GetFileInformationByHandle(handle, out var information)
            || (information.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0
            || information.NumberOfLinks != 1
            || GetFileType(handle) != WindowsDiskFileType)
        {
            handle.Dispose();
            throw new IOException("Le fichier de version est un lien, un fichier spécial ou possède plusieurs liens physiques.");
        }

        return new FileStream(handle, FileAccess.Read);
    }

    private static UnixFileMode? EnsureSingleHardLink(FileStream stream)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        var stat = Marshal.AllocHGlobal(256);
        try
        {
            if (FStat(stream.SafeFileHandle.DangerousGetHandle().ToInt32(), stat) != 0)
            {
                throw new IOException("Impossible de vérifier les liens physiques du fichier de version.");
            }

            var links = OperatingSystem.IsMacOS()
                ? Marshal.ReadInt16(stat, 6)
                : Marshal.ReadInt64(stat, 16);
            if (links != 1)
            {
                throw new IOException("Les fichiers de version avec plusieurs liens physiques sont refusés.");
            }

            var mode = OperatingSystem.IsMacOS()
                ? (uint)Marshal.ReadInt16(stat, 4)
                : unchecked((uint)Marshal.ReadInt32(stat, 24));
            if ((mode & 0xF000) != 0x8000)
            {
                throw new IOException("Le chemin de version ne désigne pas un fichier ordinaire.");
            }

            return (UnixFileMode)(mode & 0x0FFF);
        }
        finally
        {
            Marshal.FreeHGlobal(stat);
        }
    }

    private static bool FixedTimeEquals(string? left, string right) =>
        IsSha256(left)
        && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left!), Convert.FromHexString(right));

    private static void EnsureLocalProjectPath(string path)
    {
        if (!Path.IsPathFullyQualified(path)
            || path.StartsWith(@"\\", StringComparison.Ordinal)
            || path.StartsWith("//", StringComparison.Ordinal))
        {
            throw new ArgumentException("Le dossier de projet doit être un chemin local absolu.", nameof(path));
        }

        if (OperatingSystem.IsWindows())
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path))
                ?? throw new ArgumentException("Impossible de déterminer le lecteur du projet.", nameof(path));
            EnsureLocalDriveType(new DriveInfo(root).DriveType);
        }
    }

    internal static void EnsureLocalDriveType(DriveType driveType)
    {
        if (driveType == DriveType.Network)
        {
            throw new ArgumentException("Les lecteurs Windows mappés sur le réseau sont refusés.");
        }

        if (driveType is DriveType.Unknown or DriveType.NoRootDirectory)
        {
            throw new ArgumentException("Le type de lecteur ne permet pas de confirmer un dossier local.");
        }
    }

    private sealed record FileSnapshot(string Text, string Sha256, UnixFileMode? UnixMode);

    [DllImport("libc", EntryPoint = "fstat", ExactSpelling = true)]
    private static extern int FStat(int descriptor, IntPtr buffer);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string path,
        uint genericRead,
        uint share,
        IntPtr security,
        uint creation,
        uint flags,
        IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out WindowsFileInformation information);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetFileType(SafeFileHandle handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowsFileInformation
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    private static void EnsureNoLinkedPath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath)
            ?? throw new IOException("Impossible de déterminer la racine du chemin.");
        var current = root;
        var parts = Path.GetRelativePath(root, fullPath)
            .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

        for (var index = 0; index < parts.Length; index++)
        {
            current = Path.Combine(current, parts[index]);
            FileSystemInfo entry = Directory.Exists(current)
                ? new DirectoryInfo(current)
                : new FileInfo(current);
            if (entry.LinkTarget is not null
                || (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                throw new IOException("Les liens symboliques et points de réanalyse sont refusés.");
            }
        }
    }
}
