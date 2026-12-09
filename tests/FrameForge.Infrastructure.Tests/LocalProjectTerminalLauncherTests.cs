using System.ComponentModel;
using System.Diagnostics;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalProjectTerminalLauncherTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Environment.CurrentDirectory, $"terminal test ; $(ignored) {Guid.NewGuid():N}");

    public LocalProjectTerminalLauncherTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void StartsRecognizedTerminalWithProjectPathAsAnArgument()
    {
        ProcessStartInfo? captured = null;
        var launcher = new LocalProjectTerminalLauncher(_ => true, info =>
        {
            captured = info;
            return true;
        });
        var terminal = launcher.GetAvailableTerminals().First();

        var result = launcher.Open(terminal.Id, directory);

        Assert.True(result.Succeeded);
        Assert.NotNull(captured);
        Assert.True(Path.IsPathFullyQualified(captured.FileName));
        Assert.False(captured.UseShellExecute);
        Assert.Equal(directory, captured.WorkingDirectory);
        Assert.Empty(captured.Arguments);
        Assert.Equal(directory, captured.ArgumentList[^1]);
        switch (terminal.Id)
        {
            case "macos-terminal":
            case "iterm2":
                Assert.Equal("/usr/bin/open", captured.FileName);
                Assert.Equal("-a", captured.ArgumentList[0]);
                Assert.True(Path.IsPathFullyQualified(captured.ArgumentList[1]));
                Assert.Equal(3, captured.ArgumentList.Count);
                break;
            case "gnome-terminal":
                Assert.Equal("/usr/bin/gnome-terminal", captured.FileName);
                Assert.Equal(["--working-directory", directory], captured.ArgumentList);
                break;
            case "konsole":
                Assert.Equal("/usr/bin/konsole", captured.FileName);
                Assert.Equal(["--workdir", directory], captured.ArgumentList);
                break;
            case "xfce-terminal":
                Assert.Equal("/usr/bin/xfce4-terminal", captured.FileName);
                Assert.Equal(["--working-directory", directory], captured.ArgumentList);
                break;
            case "windows-terminal":
                Assert.True(captured.FileName.EndsWith("WindowsApps/wt.exe", StringComparison.Ordinal)
                    || captured.FileName.EndsWith(@"WindowsApps\wt.exe", StringComparison.Ordinal));
                Assert.Equal(["-d", directory], captured.ArgumentList);
                break;
            default:
                throw new InvalidOperationException($"Unexpected terminal ID: {terminal.Id}");
        }
        Assert.Contains("lancé", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReportsUnavailableTerminalAndDoesNotStartIt()
    {
        var available = true;
        var started = false;
        var launcher = new LocalProjectTerminalLauncher(_ => available, _ =>
        {
            started = true;
            return true;
        });
        var terminal = launcher.GetAvailableTerminals().First();
        available = false;

        Assert.Empty(launcher.GetAvailableTerminals());
        var result = launcher.Open(terminal.Id, directory);

        Assert.False(result.Succeeded);
        Assert.Contains("introuvable", result.Message, StringComparison.Ordinal);
        Assert.False(started);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    [InlineData("/usr/bin/sh")]
    public void RejectsUnrecognizedTerminalSelections(string? selection)
    {
        var launcher = new LocalProjectTerminalLauncher(_ => true, _ => throw new InvalidOperationException("unexpected"));

        var result = launcher.Open(selection, directory);

        Assert.False(result.Succeeded);
        Assert.Contains("Sélectionnez", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("relative/path")]
    [InlineData("/invalid\0path")]
    public void RejectsInvalidProjectPaths(string? path)
    {
        var launcher = new LocalProjectTerminalLauncher(_ => true, _ => throw new InvalidOperationException("unexpected"));

        Assert.False(launcher.Open("macos-terminal", path).Succeeded);
    }

    [Fact]
    public void ReportsMissingFolderAndLaunchFailures()
    {
        var launcher = new LocalProjectTerminalLauncher(_ => true, _ => throw new Win32Exception("refus"));
        Assert.Contains("n’existe plus", launcher.Open("gnome-terminal", Path.Combine(directory, "absent")).Message,
            StringComparison.Ordinal);

        var terminal = launcher.GetAvailableTerminals()[0];
        var failed = launcher.Open(terminal.Id, directory);

        Assert.False(failed.Succeeded);
        Assert.Contains("refus", failed.Message, StringComparison.Ordinal);

        launcher = new LocalProjectTerminalLauncher(_ => true, _ => false);
        Assert.False(launcher.Open(terminal.Id, directory).Succeeded);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
