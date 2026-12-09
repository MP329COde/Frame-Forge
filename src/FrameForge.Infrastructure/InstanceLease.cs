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

    private static FileStream OpenUnix(string path)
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
                    if (Flock(created.SafeFileHandle, 2 | 4) != 0) throw new IOException("Instance déjà utilisée ou verrou inaccessible.");
                    return created;
                }
                catch { created.Dispose(); throw; }
            }
            var handle = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
            try
            {
                if (Flock(handle, 2 | 4) != 0) throw new IOException("Instance déjà utilisée ou verrou inaccessible.");
                return new FileStream(handle, FileAccess.ReadWrite);
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }
        finally { directoryHandle?.Dispose(); }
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
    [DllImport("libc", EntryPoint = "flock", ExactSpelling = true)]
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
