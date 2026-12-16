using System.Buffers;
using System.Buffers.Text;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed class LinuxSecretServiceSecretStore : ISecretStore
{
    private const string ServiceAttribute = "com.frameforge.secrets";
    private readonly ISecretToolRunner runner;
    private readonly bool enforceLinuxPlatform;
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public LinuxSecretServiceSecretStore()
        : this(new SecretToolRunner(), enforceLinuxPlatform: true)
    {
    }

    internal LinuxSecretServiceSecretStore(
        ISecretToolRunner runner,
        bool enforceLinuxPlatform = false)
    {
        ArgumentNullException.ThrowIfNull(runner);
        this.runner = runner;
        this.enforceLinuxPlatform = enforceLinuxPlatform;
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();
        ArgumentNullException.ThrowIfNull(value);

        var account = ValidateKey(key);
        var secretBytes = StrictUtf8.GetBytes(value);
        var encodedSecret = new byte[Base64.GetMaxEncodedToUtf8Length(secretBytes.Length)];
        try
        {
            var status = Base64.EncodeToUtf8(secretBytes, encodedSecret, out _, out var encodedLength);
            if (status != OperationStatus.Done)
            {
                throw new InvalidOperationException("Le secret n'a pas pu être encodé pour Secret Service.");
            }

            var arguments = new[]
            {
                "store",
                "--label=FrameForge",
                "service",
                ServiceAttribute,
                "account",
                account
            };
            var result = await runner.RunAsync(
                arguments,
                encodedSecret.AsMemory(0, encodedLength),
                cancellationToken);
            try
            {
                EnsureSuccess(result, "enregistrement");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(result.StandardOutput);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secretBytes);
            CryptographicOperations.ZeroMemory(encodedSecret);
        }
    }

    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();

        var arguments = new[]
        {
            "lookup",
            "service",
            ServiceAttribute,
            "account",
            ValidateKey(key)
        };
        var result = await runner.RunAsync(arguments, input: null, cancellationToken);
        try
        {
            if (result.ExitCode != 0)
            {
                if (!result.HasStandardError && result.StandardOutput.Length == 0)
                {
                    return null;
                }

                throw CreateUnavailableException("lecture", result.ExitCode);
            }

            var secretBytes = DecodeSecret(result.StandardOutput);
            try
            {
                return StrictUtf8.GetString(secretBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secretBytes);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(result.StandardOutput);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfPlatformUnsupported();

        var arguments = new[]
        {
            "clear",
            "service",
            ServiceAttribute,
            "account",
            ValidateKey(key)
        };
        var result = await runner.RunAsync(arguments, input: null, cancellationToken);
        try
        {
            // `secret-tool clear` renvoie 1 sans aucune sortie quand rien ne correspond : la suppression
            // reste idempotente, comme sous macOS et Windows. Un service indisponible écrit une erreur.
            if (result.ExitCode != 0 && !result.HasStandardError && result.StandardOutput.Length == 0)
            {
                return;
            }

            EnsureSuccess(result, "suppression");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(result.StandardOutput);
        }
    }

    private static byte[] DecodeSecret(byte[] output)
    {
        var encodedLength = output.Length;
        while (encodedLength > 0 && output[encodedLength - 1] is (byte)'\r' or (byte)'\n')
        {
            encodedLength--;
        }

        var decoded = new byte[Base64.GetMaxDecodedFromUtf8Length(encodedLength)];
        var status = Base64.DecodeFromUtf8(
            output.AsSpan(0, encodedLength),
            decoded,
            out var bytesConsumed,
            out var bytesWritten);
        if (status != OperationStatus.Done || bytesConsumed != encodedLength)
        {
            CryptographicOperations.ZeroMemory(decoded);
            throw new InvalidDataException("Secret Service a renvoyé un secret encodé invalide.");
        }

        var secret = decoded.AsSpan(0, bytesWritten).ToArray();
        CryptographicOperations.ZeroMemory(decoded);
        return secret;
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

    private static void EnsureSuccess(SecretToolResult result, string operation)
    {
        if (result.ExitCode != 0)
        {
            throw CreateUnavailableException(operation, result.ExitCode);
        }
    }

    private static SecretStoreUnavailableException CreateUnavailableException(string operation, int exitCode)
    {
        return new SecretStoreUnavailableException(
            $"Avertissement : Secret Service est indisponible pour {operation} (code {exitCode}). "
            + "Aucun secret n'a été enregistré dans un stockage de repli.");
    }

    private void ThrowIfPlatformUnsupported()
    {
        if (enforceLinuxPlatform && !OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException(
                "Le stockage Secret Service n'est disponible que sous Linux.");
        }
    }
}

public sealed class SecretStoreUnavailableException(string message) : InvalidOperationException(message);

internal interface ISecretToolRunner
{
    public Task<SecretToolResult> RunAsync(
        IReadOnlyList<string> arguments,
        ReadOnlyMemory<byte>? input,
        CancellationToken cancellationToken);
}

internal sealed record SecretToolResult(int ExitCode, byte[] StandardOutput, bool HasStandardError);

internal sealed class SecretToolRunner : ISecretToolRunner
{
    private const int MaximumOutputBytes = 16 * 1024 * 1024;
    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromMinutes(2);

    public async Task<SecretToolResult> RunAsync(
        IReadOnlyList<string> arguments,
        ReadOnlyMemory<byte>? input,
        CancellationToken cancellationToken)
    {
        var command = ProcessCommandResolver.Resolve("secret-tool", arguments);
        var startInfo = new ProcessStartInfo
        {
            FileName = command.Executable,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new SecretStoreUnavailableException(
                    "Avertissement : l'outil secret-tool n'a pas pu démarrer.");
            }
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            throw new SecretStoreUnavailableException(
                "Avertissement : secret-tool ou le service Secret Service est indisponible.");
        }

        using var timeoutSource = new CancellationTokenSource(ProcessTimeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);
        var standardOutputTask = ReadStandardOutputAsync(
            process.StandardOutput.BaseStream,
            linkedSource.Token);
        var standardErrorTask = DrainStandardErrorAsync(
            process.StandardError.BaseStream,
            linkedSource.Token);
        var waitTask = process.WaitForExitAsync(linkedSource.Token);

        try
        {
            if (input is { } inputBytes)
            {
                await process.StandardInput.BaseStream.WriteAsync(inputBytes, linkedSource.Token);
                await process.StandardInput.BaseStream.WriteAsync("\n"u8.ToArray(), linkedSource.Token);
            }

            process.StandardInput.Close();
            var firstCompleted = await Task.WhenAny(waitTask, standardOutputTask);
            if (firstCompleted == standardOutputTask && standardOutputTask.IsFaulted)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
                await standardErrorTask;
                await standardOutputTask;
            }

            await waitTask;
            var standardOutput = await standardOutputTask;
            var hasStandardError = await standardErrorTask;
            return new SecretToolResult(process.ExitCode, standardOutput, hasStandardError);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync(CancellationToken.None);
            try
            {
                await Task.WhenAll(standardOutputTask, standardErrorTask);
            }
            catch (OperationCanceledException)
            {
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new SecretStoreUnavailableException(
                "Avertissement : l'opération Secret Service a dépassé le délai autorisé.");
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ObjectDisposedException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }

            throw;
        }
    }

    private static async Task<byte[]> ReadStandardOutputAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int bytesRead;
        while ((bytesRead = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (output.Length + bytesRead > MaximumOutputBytes)
            {
                throw new InvalidDataException("La sortie de secret-tool dépasse la limite autorisée.");
            }

            output.Write(buffer, 0, bytesRead);
        }

        return output.ToArray();
    }

    private static async Task<bool> DrainStandardErrorAsync(Stream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var hasOutput = false;
        int bytesRead;
        while ((bytesRead = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hasOutput = true;
        }

        return hasOutput;
    }
}
