using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FrameForge.Infrastructure;

internal static class SafeLocalFile
{
    internal static FileStream OpenRead(string path)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return File.OpenRead(path);
        }

        // Directory handles prevent following an ancestor replaced with a link during the read.
        var noFollow = OperatingSystem.IsMacOS() ? 0x100 : 0x20000;
        var directoryOnly = OperatingSystem.IsMacOS() ? 0x100000 : 0x10000;
        var nonBlocking = OperatingSystem.IsMacOS() ? 0x4 : 0x800;
        var root = Path.GetPathRoot(path)!;
        var descriptor = Open(root, noFollow | directoryOnly);
        if (descriptor < 0)
        {
            throw new IOException("Unable to open local directory.");
        }

        var handle = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
        try
        {
            var parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
            for (var index = 0; index < parts.Length; index++)
            {
                var last = index == parts.Length - 1;
                descriptor = OpenAt(handle, parts[index], noFollow | (last ? nonBlocking : directoryOnly));
                if (descriptor < 0)
                {
                    throw new IOException("Unable to open local file.");
                }

                var next = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
                handle.Dispose();
                handle = next;
            }

            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    [DllImport("libc", EntryPoint = "open", ExactSpelling = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "openat", ExactSpelling = true)]
    private static extern int OpenAt(SafeFileHandle directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}
