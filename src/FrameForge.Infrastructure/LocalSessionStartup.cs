using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace FrameForge.Infrastructure;

public interface ISessionStartup
{
    public bool IsSupported { get; }
    public bool IsEnabled();
    public void SetEnabled(bool enabled);
}

public sealed class LocalSessionStartup : ISessionStartup
{
    private readonly string? path;
    private readonly string? content;
    private readonly IWindowsStartupRegistry? windowsRegistry;

    public LocalSessionStartup()
        : this(GetDefaultPath(), Environment.ProcessPath, OperatingSystem.IsMacOS())
    {
        if (OperatingSystem.IsWindows() && IsValidWindowsExecutable(Environment.ProcessPath))
        {
            windowsRegistry = new WindowsStartupRegistry();
            content = $"\"{Environment.ProcessPath}\"";
        }
    }

    internal LocalSessionStartup(string? executable, IWindowsStartupRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        if (IsValidWindowsExecutable(executable))
        {
            windowsRegistry = registry;
            content = $"\"{executable}\"";
        }
    }

    public LocalSessionStartup(string? path, string? executable, bool macOS)
    {
        if (path is null || executable is null || !Path.IsPathFullyQualified(path)
            || !Path.IsPathFullyQualified(executable)
            || !string.Equals(Path.GetFileName(executable), "FrameForge.Desktop", StringComparison.Ordinal)
            || executable.Any(character => char.IsControl(character)
                || (!macOS && character is '\\' or '"' or '`' or '$' or '%')))
        {
            return;
        }

        this.path = Path.GetFullPath(path);
        content = macOS
            ? new XDocument(new XElement("plist", new XAttribute("version", "1.0"),
                new XElement("dict",
                    new XElement("key", "Label"), new XElement("string", "io.frameforge.desktop"),
                    new XElement("key", "ProgramArguments"), new XElement("array", new XElement("string", executable)),
                    new XElement("key", "RunAtLoad"), new XElement("true")))).ToString()
            : "[Desktop Entry]\nType=Application\nName=FrameForge\nExec=\"" + executable + "\"\nTerminal=false\n";
    }

    public bool IsSupported => path is not null || windowsRegistry is not null;

    public bool IsEnabled()
    {
        EnsureSupported();
        if (windowsRegistry is not null)
        {
            using var transaction = windowsRegistry.Open(create: false);
            return transaction is not null && ReadWindowsEntry(transaction);
        }
        ValidatePath();
        if (!File.Exists(path))
        {
            return false;
        }

        if (!ReadOwnedFile())
        {
            throw new IOException("Une configuration de lancement étrangère existe déjà ; elle est conservée.");
        }
        return true;
    }

    public void SetEnabled(bool enabled)
    {
        EnsureSupported();
        if (windowsRegistry is not null)
        {
            using var transaction = windowsRegistry.Open(create: enabled);
            if (transaction is null)
            {
                return;
            }
            var exists = ReadWindowsEntry(transaction);
            if (enabled && !exists)
            {
                transaction.Write(content!);
                transaction.Commit();
            }
            else if (!enabled && exists)
            {
                transaction.Delete();
                transaction.Commit();
            }
            return;
        }
        ValidatePath();
        if (File.Exists(path))
        {
            if (!ReadOwnedFile())
            {
                throw new IOException("Une configuration de lancement étrangère existe déjà ; elle est conservée.");
            }

            if (!enabled)
            {
                File.Delete(path!);
            }
            return;
        }

        if (!enabled)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path!)!);
        ValidatePath();
        var created = false;
        try
        {
            using var stream = new FileStream(path!, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(content);
        }
        catch
        {
            if (created)
            {
                File.Delete(path!);
            }
            throw;
        }
    }

    private bool ReadWindowsEntry(IWindowsStartupTransaction transaction)
    {
        var entry = transaction.Read();
        if (!entry.Exists)
        {
            return false;
        }
        if (!entry.IsString || !string.Equals(entry.Value, content, StringComparison.Ordinal))
        {
            throw new IOException("Une configuration de lancement étrangère existe déjà ; elle est conservée.");
        }
        return true;
    }

    private static bool IsValidWindowsExecutable(string? executable) =>
        executable is not null
        && Path.IsPathFullyQualified(executable)
        && string.Equals(Path.GetFileName(executable), "FrameForge.Desktop.exe", StringComparison.OrdinalIgnoreCase)
        && executable.Length + 2 <= 260
        && !executable.Any(character => char.IsControl(character) || character is '"' or '%');

    private bool ReadOwnedFile()
    {
        var info = new FileInfo(path!);
        if (info.Length > 16_384)
        {
            return false;
        }
        return string.Equals(File.ReadAllText(path!), content, StringComparison.Ordinal);
    }

    private void ValidatePath()
    {
        for (var item = new FileInfo(path!) as FileSystemInfo; item is not null;
             item = item switch { FileInfo file => file.Directory, DirectoryInfo directory => directory.Parent, _ => null })
        {
            item.Refresh();
            if (item.LinkTarget is not null || (item.Exists && (item.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                throw new IOException("Le chemin de lancement ne peut pas traverser de lien symbolique.");
            }
        }
    }

    private void EnsureSupported()
    {
        if (!IsSupported)
        {
            throw new NotSupportedException("Le lancement de session exige une application native FrameForge sur Windows, Linux ou macOS.");
        }


    }

    private static string? GetDefaultPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!Path.IsPathFullyQualified(home))
        {
            return null;
        }
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(home, "Library", "LaunchAgents", "io.frameforge.desktop.plist");
        }
        if (OperatingSystem.IsLinux())
        {
            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(config))
            {
                config = Path.Combine(home, ".config");
            }
            return Path.IsPathFullyQualified(config) ? Path.Combine(config, "autostart", "frameforge.desktop") : null;
        }
        return null;
    }
}

internal readonly record struct WindowsStartupEntry(bool Exists, bool IsString, string? Value);

internal interface IWindowsStartupRegistry
{
    public IWindowsStartupTransaction? Open(bool create);
}

internal interface IWindowsStartupTransaction : IDisposable
{
    public WindowsStartupEntry Read();
    public void Write(string value);
    public void Delete();
    public void Commit();
}

internal sealed class WindowsStartupRegistry : IWindowsStartupRegistry
{
    // A registry transaction makes the ownership check and mutation one operation;
    // a concurrent non-transactional change aborts it rather than being overwritten.
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "FrameForge";
    private const int NotFound = 2;
    private const int Access = 0x0001 | 0x0002 | 0x0100;
    private static readonly IntPtr CurrentUser = new(unchecked((int)0x80000001));

    public IWindowsStartupTransaction? Open(bool create)
    {
        var transaction = NativeMethods.CreateTransaction(IntPtr.Zero, IntPtr.Zero, 0, 0, 0, 0, null);
        if (transaction.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            transaction.Dispose();
            throw Error(error);
        }

        SafeRegistryHandle key;
        var result = create
            ? NativeMethods.RegCreateKeyTransacted(CurrentUser, RunKey, 0, null, 0, Access,
                IntPtr.Zero, out key, out _, transaction, IntPtr.Zero)
            : NativeMethods.RegOpenKeyTransacted(CurrentUser, RunKey, 0, Access, out key, transaction, IntPtr.Zero);
        if (result != 0)
        {
            transaction.Dispose();
            if (!create && result == NotFound)
            {
                return null;
            }
            throw Error(result);
        }

        return new RegistryTransaction(transaction, key);
    }

    private static IOException Error(int code) => new($"Accès au registre de lancement impossible : {new Win32Exception(code).Message}");

    private sealed class RegistryTransaction(SafeTransactionHandle transaction, SafeRegistryHandle key) : IWindowsStartupTransaction
    {
        public WindowsStartupEntry Read()
        {
            uint size = 0;
            var result = NativeMethods.RegQueryValueEx(key, ValueName, IntPtr.Zero, out var type, null, ref size);
            if (result == NotFound)
            {
                return new(false, false, null);
            }
            if (result != 0)
            {
                throw Error(result);
            }
            if (type != 1 || size is < 2 or > 32768 || size % 2 != 0)
            {
                return new(true, false, null);
            }
            var bytes = new byte[size];
            result = NativeMethods.RegQueryValueEx(key, ValueName, IntPtr.Zero, out type, bytes, ref size);
            if (result != 0)
            {
                throw Error(result);
            }
            if (type != 1 || size < 2 || size % 2 != 0 || bytes[size - 1] != 0 || bytes[size - 2] != 0)
            {
                return new(true, false, null);
            }
            return new(true, true, Encoding.Unicode.GetString(bytes, 0, checked((int)size - 2)));
        }

        public void Write(string value)
        {
            var bytes = Encoding.Unicode.GetBytes(value + "\0");
            var result = NativeMethods.RegSetValueEx(key, ValueName, 0, 1, bytes, (uint)bytes.Length);
            if (result != 0)
            {
                throw Error(result);
            }
        }

        public void Delete()
        {
            var result = NativeMethods.RegDeleteValue(key, ValueName);
            if (result != 0)
            {
                throw Error(result);
            }
        }

        public void Commit()
        {
            if (!NativeMethods.CommitTransaction(transaction))
            {
                throw Error(Marshal.GetLastWin32Error());
            }
        }

        public void Dispose()
        {
            key.Dispose();
            transaction.Dispose();
        }
    }

    private sealed class SafeTransactionHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeTransactionHandle() : base(ownsHandle: true) { }
        protected override bool ReleaseHandle() => NativeMethods.CloseHandle(handle);
    }

    private static class NativeMethods
    {
        [DllImport("KtmW32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeTransactionHandle CreateTransaction(IntPtr attributes, IntPtr uow, uint options,
            uint isolationLevel, uint isolationFlags, uint timeout, string? description);

        [DllImport("KtmW32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CommitTransaction(SafeTransactionHandle transaction);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("advapi32.dll", EntryPoint = "RegOpenKeyTransactedW", CharSet = CharSet.Unicode)]
        public static extern int RegOpenKeyTransacted(IntPtr root, string subKey, uint options, int access,
            out SafeRegistryHandle key, SafeTransactionHandle transaction, IntPtr reserved);

        [DllImport("advapi32.dll", EntryPoint = "RegCreateKeyTransactedW", CharSet = CharSet.Unicode)]
        public static extern int RegCreateKeyTransacted(IntPtr root, string subKey, uint reserved, string? keyClass,
            uint options, int access, IntPtr security, out SafeRegistryHandle key, out uint disposition,
            SafeTransactionHandle transaction, IntPtr extendedParameter);

        [DllImport("advapi32.dll", EntryPoint = "RegQueryValueExW", CharSet = CharSet.Unicode)]
        public static extern int RegQueryValueEx(SafeRegistryHandle key, string valueName, IntPtr reserved,
            out uint type, [Out] byte[]? data, ref uint size);

        [DllImport("advapi32.dll", EntryPoint = "RegSetValueExW", CharSet = CharSet.Unicode)]
        public static extern int RegSetValueEx(SafeRegistryHandle key, string valueName, uint reserved,
            uint type, byte[] data, uint size);

        [DllImport("advapi32.dll", EntryPoint = "RegDeleteValueW", CharSet = CharSet.Unicode)]
        public static extern int RegDeleteValue(SafeRegistryHandle key, string valueName);
    }
}
