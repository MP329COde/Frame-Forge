using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FrameForge.Infrastructure;

internal static class InstanceLease
{
    internal static IDisposable Open(string path)
    {
        if (OperatingSystem.IsWindows()) return OpenWindows(path);
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Verrou d’instance non pris en charge.");
        return OpenUnix(path);
    }

    private static IDisposable OpenUnix(string path)
    {
        var mac = OperatingSystem.IsMacOS();
        var noFollow = mac ? 0x100 : 0x20000;
        var directoryOnly = mac ? 0x100000 : 0x10000;
        var nonBlocking = mac ? 0x4 : 0x800;
        var closeOnExec = mac ? 0x1000000 : 0x80000;
        var root = Path.GetPathRoot(path)!;
        var descriptor = OpenNative(root, noFollow | directoryOnly | closeOnExec);
        if (descriptor < 0) throw new IOException("Impossible d’ouvrir le dossier du verrou d’instance.");
        using var rootHandle = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
        SafeFileHandle? directoryHandle = null;
        try
        {
            var parent = rootHandle;
            var parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
            foreach (var part in parts[..^1])
            {
                descriptor = OpenAt(parent, part, noFollow | directoryOnly | closeOnExec);
                if (descriptor < 0) throw new IOException("Dossier du verrou d’instance invalide.");
                var next = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
                directoryHandle?.Dispose();
                directoryHandle = next;
                parent = next;
            }
            // O_NOFOLLOW applies atomically even if the final name is replaced while opening it.
            descriptor = OpenAt(parent, parts[^1], noFollow | nonBlocking | closeOnExec | 2);
            if (descriptor < 0)
            {
                var options = new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.ReadWrite,
                    Share = FileShare.None
                };
                if (!OperatingSystem.IsWindows())
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                var created = new FileStream(path, options);
                try
                {
                    ChangeLock(created.SafeFileHandle, 2 | 4);
                    return new UnixLease(created);
                }
                catch { created.Dispose(); throw; }
            }
            var handle = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
            try
            {
                ChangeLock(handle, 2 | 4);
                return new UnixLease(new FileStream(handle, FileAccess.ReadWrite));
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }
        finally { directoryHandle?.Dispose(); }
    }

    private static void ChangeLock(SafeFileHandle handle, int operation)
    {
        var error = RetryInterruptedFlock(() =>
        {
            var result = Flock(handle, operation);
            return (result, result == 0 ? 0 : Marshal.GetLastPInvokeError());
        });
        if (error == 0) return;
        if (error == (OperatingSystem.IsMacOS() ? 35 : 11))
            throw new IOException("Instance déjà utilisée (verrou occupé).");
        throw new IOException($"Verrou d’instance inaccessible (errno {error}).");
    }

    internal static int RetryInterruptedFlock(Func<(int Result, int Error)> attempt)
    {
        for (var retries = 0; retries < 16; retries++)
        {
            var (result, error) = attempt();
            if (result == 0) return 0;
            if (error != 4) return error == 0 ? -1 : error;
        }
        return 4;
    }

    internal sealed class UnixLease(FileStream stream) : IDisposable
    {
        private FileStream? stream = stream;

        public void Dispose()
        {
            var owned = Interlocked.Exchange(ref stream, null);
            if (owned is null) return;
            try
            {
                // A forked child can hold the open file description until exec despite O_CLOEXEC.
                ChangeLock(owned.SafeFileHandle, 8);
            }
            finally { owned.Dispose(); }
        }
    }

    private static FileStream OpenWindows(string path)
    {
        const uint genericReadWrite = 0xC0000000;
        const uint openAlways = 4;
        const uint openReparsePoint = 0x00200000;
        using var handle = CreateFile(path, genericReadWrite, 0, IntPtr.Zero, openAlways, openReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var information)
            || (information.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0
            || GetFileType(handle) != 1)
            throw new IOException("Verrou d’instance invalide ou déjà utilisé.");
        var owned = new SafeFileHandle(handle.DangerousGetHandle(), ownsHandle: true);
        handle.SetHandleAsInvalid();
        try { return new FileStream(owned, FileAccess.ReadWrite); }
        catch { owned.Dispose(); throw; }
    }

    [DllImport("libc", EntryPoint = "open", ExactSpelling = true)]
    private static extern int OpenNative([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc", EntryPoint = "openat", ExactSpelling = true)]
    private static extern int OpenAt(SafeFileHandle directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc", EntryPoint = "flock", ExactSpelling = true, SetLastError = true)]
    private static extern int Flock(SafeFileHandle handle, int operation);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetFileType(SafeFileHandle handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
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
}
