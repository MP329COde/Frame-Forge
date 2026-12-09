using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed class WindowsCredentialSecretStore : ISecretStore
{
    private const int MaximumCredentialBlobBytes = 2560;
    private const string TargetPrefix = "FrameForge/";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly IWindowsCredentialApi credentialApi;
    private readonly bool enforceWindowsPlatform;

    public WindowsCredentialSecretStore()
        : this(new WindowsCredentialApi(), enforceWindowsPlatform: true)
    {
    }

    internal WindowsCredentialSecretStore(
        IWindowsCredentialApi credentialApi,
        bool enforceWindowsPlatform = false)
    {
        ArgumentNullException.ThrowIfNull(credentialApi);
        this.credentialApi = credentialApi;
        this.enforceWindowsPlatform = enforceWindowsPlatform;
    }

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();
        ArgumentNullException.ThrowIfNull(value);

        var target = GetTargetName(key);
        var credentialBlob = StrictUtf8.GetBytes(value);
        if (credentialBlob.Length > MaximumCredentialBlobBytes)
        {
            CryptographicOperations.ZeroMemory(credentialBlob);
            throw new ArgumentException(
                $"Le secret dépasse la limite Windows de {MaximumCredentialBlobBytes} octets.",
                nameof(value));
        }

        try
        {
            credentialApi.Write(target, credentialBlob);
            return Task.CompletedTask;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(credentialBlob);
        }
    }

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();

        var credentialBlob = credentialApi.Read(GetTargetName(key));
        if (credentialBlob is null)
        {
            return Task.FromResult<string?>(null);
        }

        try
        {
            return Task.FromResult<string?>(StrictUtf8.GetString(credentialBlob));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(credentialBlob);
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();
        credentialApi.Delete(GetTargetName(key));
        return Task.CompletedTask;
    }

    private static string GetTargetName(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > 240 || key.Any(character =>
                !char.IsAsciiLetterOrDigit(character)
                && character is not '.' and not '_' and not '-'))
        {
            throw new ArgumentException(
                "La clé du secret doit contenir au plus 240 lettres ASCII, chiffres, points, tirets ou soulignements.",
                nameof(key));
        }

        return TargetPrefix + key;
    }

    private void ThrowIfPlatformUnsupported()
    {
        if (enforceWindowsPlatform && !OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "Le stockage Windows Credential Manager n'est disponible que sous Windows.");
        }
    }
}

internal interface IWindowsCredentialApi
{
    public void Write(string target, byte[] credentialBlob);

    public byte[]? Read(string target);

    public void Delete(string target);
}

internal sealed class WindowsCredentialApi : IWindowsCredentialApi
{
    private const uint GenericCredentialType = 1;
    private const uint LocalMachinePersistence = 2;
    private const int ErrorNotFound = 1168;

    public void Write(string target, byte[] credentialBlob)
    {
        var targetPointer = IntPtr.Zero;
        var commentPointer = IntPtr.Zero;
        var blobPointer = IntPtr.Zero;
        try
        {
            targetPointer = Marshal.StringToCoTaskMemUni(target);
            commentPointer = Marshal.StringToCoTaskMemUni("FrameForge application secret");
            blobPointer = Marshal.AllocHGlobal(Math.Max(credentialBlob.Length, 1));
            if (credentialBlob.Length > 0)
            {
                Marshal.Copy(credentialBlob, 0, blobPointer, credentialBlob.Length);
            }

            var credential = new NativeCredential
            {
                Type = GenericCredentialType,
                TargetName = targetPointer,
                Comment = commentPointer,
                CredentialBlobSize = checked((uint)credentialBlob.Length),
                CredentialBlob = blobPointer,
                Persist = LocalMachinePersistence
            };
            if (!WindowsCredentialNative.CredWrite(in credential, flags: 0))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
        finally
        {
            if (blobPointer != IntPtr.Zero)
            {
                if (credentialBlob.Length > 0)
                {
                    Marshal.Copy(new byte[credentialBlob.Length], 0, blobPointer, credentialBlob.Length);
                }

                Marshal.FreeHGlobal(blobPointer);
            }

            if (commentPointer != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(commentPointer);
            }

            if (targetPointer != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(targetPointer);
            }
        }
    }

    public byte[]? Read(string target)
    {
        if (!WindowsCredentialNative.CredRead(
                target,
                GenericCredentialType,
                flags: 0,
                out var credentialPointer))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error == ErrorNotFound)
            {
                return null;
            }

            throw new Win32Exception(error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(credentialPointer);
            if (credential.CredentialBlobSize > 2560
                || (credential.CredentialBlobSize > 0 && credential.CredentialBlob == IntPtr.Zero))
            {
                throw new InvalidDataException("Le secret stocké dans Windows Credential Manager est invalide.");
            }

            var credentialBlob = new byte[checked((int)credential.CredentialBlobSize)];
            if (credentialBlob.Length > 0)
            {
                Marshal.Copy(credential.CredentialBlob, credentialBlob, 0, credentialBlob.Length);
            }

            return credentialBlob;
        }
        finally
        {
            WindowsCredentialNative.CredFree(credentialPointer);
        }
    }

    public void Delete(string target)
    {
        if (!WindowsCredentialNative.CredDelete(target, GenericCredentialType, flags: 0))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != ErrorNotFound)
            {
                throw new Win32Exception(error);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeCredential
    {
        public uint Flags;
        public uint Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public NativeFileTime LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeFileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }
}

internal static class WindowsCredentialNative
{
    // Runtime marshalling avoids enabling unsafe code for generated interop stubs.
#pragma warning disable SYSLIB1054
    [DllImport("Advapi32.dll", EntryPoint = "CredWriteW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredWrite(in WindowsCredentialApi.NativeCredential credential, uint flags);

    [DllImport("Advapi32.dll", EntryPoint = "CredReadW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredRead(
        [MarshalAs(UnmanagedType.LPWStr)] string target,
        uint type,
        uint flags,
        out IntPtr credential);

    [DllImport("Advapi32.dll", EntryPoint = "CredDeleteW", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CredDelete(
        [MarshalAs(UnmanagedType.LPWStr)] string target,
        uint type,
        uint flags);

    [DllImport("Advapi32.dll", EntryPoint = "CredFree", ExactSpelling = true)]
    internal static extern void CredFree(IntPtr credential);
#pragma warning restore SYSLIB1054
}
