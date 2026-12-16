using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed class MacOSKeychainSecretStore : ISecretStore
{
    private readonly IMacOSKeychainApi keychainApi;
    private readonly bool enforceMacOSPlatform;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public MacOSKeychainSecretStore()
        : this(new MacOSKeychainApi(), enforceMacOSPlatform: true)
    {
    }

    internal MacOSKeychainSecretStore(
        IMacOSKeychainApi keychainApi,
        bool enforceMacOSPlatform = false)
    {
        ArgumentNullException.ThrowIfNull(keychainApi);
        this.keychainApi = keychainApi;
        this.enforceMacOSPlatform = enforceMacOSPlatform;
    }

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();
        ArgumentNullException.ThrowIfNull(value);

        var account = ValidateKey(key);
        var secretBytes = StrictUtf8.GetBytes(value);
        try
        {
            keychainApi.Write(account, secretBytes);
            return Task.CompletedTask;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
        }
    }

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();

        var secretBytes = keychainApi.Read(ValidateKey(key));
        if (secretBytes is null)
        {
            return Task.FromResult<string?>(null);
        }

        try
        {
            return Task.FromResult<string?>(StrictUtf8.GetString(secretBytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();
        keychainApi.Delete(ValidateKey(key));
        return Task.CompletedTask;
    }

    private static string ValidateKey(string key)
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

        return key;
    }

    private void ThrowIfPlatformUnsupported()
    {
        if (enforceMacOSPlatform && !OperatingSystem.IsMacOS())
        {
            throw new PlatformNotSupportedException(
                "Le trousseau macOS n'est disponible que sous macOS.");
        }
    }
}

internal interface IMacOSKeychainApi
{
    public void Write(string account, byte[] secretBytes);

    public byte[]? Read(string account);

    public void Delete(string account);
}

internal sealed class MacOSKeychainApi : IMacOSKeychainApi
{
    private const int Success = 0;
    private const int ItemNotFound = -25300;
    private const int DuplicateItem = -25299;
    private const string ServiceName = "com.frameforge.secrets";

    public void Write(string account, byte[] secretBytes)
    {
        var serviceBytes = Encoding.UTF8.GetBytes(ServiceName);
        var accountBytes = Encoding.UTF8.GetBytes(account);
        var status = MacOSKeychainNative.SecKeychainAddGenericPassword(
            IntPtr.Zero,
            checked((uint)serviceBytes.Length),
            serviceBytes,
            checked((uint)accountBytes.Length),
            accountBytes,
            checked((uint)secretBytes.Length),
            secretBytes,
            out var itemReference);

        if (status == DuplicateItem)
        {
            var existingSecretData = IntPtr.Zero;
            try
            {
                status = Find(
                    serviceBytes,
                    accountBytes,
                    out _,
                    out existingSecretData,
                    out itemReference);
                if (status == Success)
                {
                    status = MacOSKeychainNative.SecKeychainItemModifyAttributesAndData(
                        itemReference,
                        IntPtr.Zero,
                        checked((uint)secretBytes.Length),
                        secretBytes);
                }
            }
            finally
            {
                ReleaseItem(itemReference, existingSecretData);
            }
        }
        else
        {
            ReleaseItem(itemReference, IntPtr.Zero);
        }

        EnsureSuccess(status);
    }

    public byte[]? Read(string account)
    {
        var serviceBytes = Encoding.UTF8.GetBytes(ServiceName);
        var accountBytes = Encoding.UTF8.GetBytes(account);
        var status = Find(
            serviceBytes,
            accountBytes,
            out var secretLength,
            out var secretData,
            out var itemReference);
        if (status == ItemNotFound)
        {
            ReleaseItem(itemReference, secretData);
            return null;
        }

        if (status != Success)
        {
            ReleaseItem(itemReference, secretData);
            EnsureSuccess(status);
        }

        try
        {
            if (secretLength > 16 * 1024 * 1024
                || (secretLength > 0 && secretData == IntPtr.Zero))
            {
                throw new InvalidDataException("Le secret stocké dans le trousseau macOS est invalide.");
            }

            var secretBytes = new byte[checked((int)secretLength)];
            if (secretBytes.Length > 0)
            {
                Marshal.Copy(secretData, secretBytes, 0, secretBytes.Length);
            }

            return secretBytes;
        }
        finally
        {
            ReleaseItem(itemReference, secretData);
        }
    }

    public void Delete(string account)
    {
        var serviceBytes = Encoding.UTF8.GetBytes(ServiceName);
        var accountBytes = Encoding.UTF8.GetBytes(account);
        var status = Find(
            serviceBytes,
            accountBytes,
            out _,
            out var secretData,
            out var itemReference);
        if (status == ItemNotFound)
        {
            ReleaseItem(itemReference, secretData);
            return;
        }

        if (status != Success)
        {
            ReleaseItem(itemReference, secretData);
            EnsureSuccess(status);
        }
        try
        {
            EnsureSuccess(MacOSKeychainNative.SecKeychainItemDelete(itemReference));
        }
        finally
        {
            ReleaseItem(itemReference, secretData);
        }
    }

    private static int Find(
        byte[] serviceBytes,
        byte[] accountBytes,
        out uint secretLength,
        out IntPtr secretData,
        out IntPtr itemReference)
    {
        return MacOSKeychainNative.SecKeychainFindGenericPassword(
            IntPtr.Zero,
            checked((uint)serviceBytes.Length),
            serviceBytes,
            checked((uint)accountBytes.Length),
            accountBytes,
            out secretLength,
            out secretData,
            out itemReference);
    }

    private static void ReleaseItem(IntPtr itemReference, IntPtr secretData)
    {
        if (secretData != IntPtr.Zero)
        {
            MacOSKeychainNative.SecKeychainItemFreeContent(IntPtr.Zero, secretData);
        }

        if (itemReference != IntPtr.Zero)
        {
            MacOSKeychainNative.CFRelease(itemReference);
        }
    }

    private static void EnsureSuccess(int status)
    {
        if (status != Success)
        {
            throw new InvalidOperationException($"L’API du trousseau macOS a échoué (code {status}).");
        }
    }
}

// Runtime marshalling avoids enabling unsafe code for generated interop stubs.
#pragma warning disable SYSLIB1054
internal static class MacOSKeychainNative
{
    [DllImport(
        "/System/Library/Frameworks/Security.framework/Security",
        EntryPoint = "SecKeychainAddGenericPassword",
        ExactSpelling = true)]
    internal static extern int SecKeychainAddGenericPassword(
        IntPtr keychain,
        uint serviceNameLength,
        byte[] serviceName,
        uint accountNameLength,
        byte[] accountName,
        uint passwordLength,
        byte[] passwordData,
        out IntPtr itemReference);

    [DllImport(
        "/System/Library/Frameworks/Security.framework/Security",
        EntryPoint = "SecKeychainFindGenericPassword",
        ExactSpelling = true)]
    internal static extern int SecKeychainFindGenericPassword(
        IntPtr keychain,
        uint serviceNameLength,
        byte[] serviceName,
        uint accountNameLength,
        byte[] accountName,
        out uint passwordLength,
        out IntPtr passwordData,
        out IntPtr itemReference);

    [DllImport(
        "/System/Library/Frameworks/Security.framework/Security",
        EntryPoint = "SecKeychainItemModifyAttributesAndData",
        ExactSpelling = true)]
    internal static extern int SecKeychainItemModifyAttributesAndData(
        IntPtr itemReference,
        IntPtr attributes,
        uint length,
        byte[] data);

    [DllImport(
        "/System/Library/Frameworks/Security.framework/Security",
        EntryPoint = "SecKeychainItemDelete",
        ExactSpelling = true)]
    internal static extern int SecKeychainItemDelete(IntPtr itemReference);

    [DllImport(
        "/System/Library/Frameworks/Security.framework/Security",
        EntryPoint = "SecKeychainItemFreeContent",
        ExactSpelling = true)]
    internal static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);

    [DllImport(
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",
        EntryPoint = "CFRelease",
        ExactSpelling = true)]
    internal static extern void CFRelease(IntPtr cfObject);
}
#pragma warning restore SYSLIB1054
