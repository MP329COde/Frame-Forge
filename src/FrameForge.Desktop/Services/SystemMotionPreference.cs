using System.Diagnostics;

namespace FrameForge.Desktop.Services;

/// <summary>
/// Lit la préférence système « Réduire les animations » quand elle est accessible sans dépendance native.
/// Seul macOS est pris en charge : la lecture passe par <c>/usr/bin/defaults</c> (exécutable et arguments
/// séparés). Windows et Linux ne sont pas lus : le réglage de FrameForge reste alors la seule source.
/// </summary>
public static class SystemMotionPreference
{
    public static bool ReducesMotion() =>
        OperatingSystem.IsMacOS() && ParseDefaultsOutput(ReadMacOsValue());

    /// <summary>Interprète la sortie de <c>defaults read</c> : « 1 » ou « true » signifie réduit.</summary>
    public static bool ParseDefaultsOutput(string? output) =>
        output?.Trim() is "1" or "true" or "TRUE" or "YES";

    private static string? ReadMacOsValue()
    {
        try
        {
            var startInfo = new ProcessStartInfo("/usr/bin/defaults")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in new[] { "read", "com.apple.universalaccess", "reduceMotion" })
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(1500))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            return process.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
    }
}
