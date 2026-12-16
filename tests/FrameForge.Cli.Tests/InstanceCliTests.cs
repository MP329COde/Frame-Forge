using System.Diagnostics;

namespace FrameForge.Cli.Tests;

public sealed class InstanceCliTests
{
    [Fact]
    public async Task LoginRejectsInsecureUrlWithoutEchoingStdin()
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "frameforge.dll"));
        foreach (var argument in new[] { "instance", "login", "http://example.com", "--stdin" }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        await process.StandardInput.WriteLineAsync("cle-confidentielle-test");
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.NotEqual(0, process.ExitCode);
        Assert.DoesNotContain("cle-confidentielle-test", output + error, StringComparison.Ordinal);
    }
}
