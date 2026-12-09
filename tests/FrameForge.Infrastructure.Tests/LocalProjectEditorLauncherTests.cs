using System.ComponentModel;
using System.Diagnostics;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalProjectEditorLauncherTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Environment.CurrentDirectory, $"éditeur test ; $(ignored) {Guid.NewGuid():N}");

    public LocalProjectEditorLauncherTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void StartsSupportedEditorWithProjectAsSingleArgument()
    {
        ProcessStartInfo? captured = null;
        var launcher = new LocalProjectEditorLauncher(_ => true, info =>
        {
            captured = info;
            return true;
        });
        var editor = Assert.Single(launcher.GetAvailableEditors(), item => item.Id == "vscode");

        var result = launcher.Open(editor.Id, directory);

        Assert.True(result.Succeeded);
        Assert.NotNull(captured);
        Assert.True(Path.IsPathFullyQualified(captured.FileName));
        Assert.False(captured.UseShellExecute);
        Assert.Empty(captured.Arguments);
        Assert.Equal(directory, Assert.Single(captured.ArgumentList));
        Assert.Contains("lancé", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnavailableEditorIsNotOfferedAndIsReportedWhenItDisappears()
    {
        var available = true;
        var started = false;
        var launcher = new LocalProjectEditorLauncher(_ => available, _ =>
        {
            started = true;
            return true;
        });
        var editor = Assert.Single(launcher.GetAvailableEditors(), item => item.Id == "vscode");
        available = false;

        Assert.Empty(launcher.GetAvailableEditors());
        var result = launcher.Open(editor.Id, directory);
        Assert.False(result.Succeeded);
        Assert.Contains("introuvable", result.Message, StringComparison.Ordinal);
        Assert.False(started);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    [InlineData("/usr/bin/editor")]
    public void InvalidEditorSelectionIsRejected(string? selection)
    {
        var launcher = new LocalProjectEditorLauncher(_ => true, _ => throw new InvalidOperationException("unexpected"));

        var result = launcher.Open(selection, directory);

        Assert.False(result.Succeeded);
        Assert.Contains("Sélectionnez", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("relative/path")]
    [InlineData("/invalid\0path")]
    public void InvalidProjectPathsAreRejected(string? path)
    {
        var launcher = new LocalProjectEditorLauncher(_ => true, _ => throw new InvalidOperationException("unexpected"));
        Assert.False(launcher.Open("vscode", path).Succeeded);
    }

    [Fact]
    public void MissingProjectAndLaunchFailuresAreReported()
    {
        var launcher = new LocalProjectEditorLauncher(_ => true, _ => throw new Win32Exception("refus"));
        Assert.Contains("n’existe plus", launcher.Open("vscode", Path.Combine(directory, "absent")).Message, StringComparison.Ordinal);
        var result = launcher.Open("vscode", directory);
        Assert.False(result.Succeeded);
        Assert.Contains("refus", result.Message, StringComparison.Ordinal);

        launcher = new LocalProjectEditorLauncher(_ => true, _ => false);
        Assert.False(launcher.Open("vscode", directory).Succeeded);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
