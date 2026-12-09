using System.Diagnostics;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

[CollectionDefinition("Git environment", DisableParallelization = true)]
public sealed class GitEnvironmentCollection;

[Collection("Git environment")]
public sealed class LocalProjectGitReaderTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"git reader ; $test {Guid.NewGuid():N}");
    private readonly LocalProjectGitReader reader = new();

    public LocalProjectGitReaderTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task ReadsRealBranchCleanAndDirtyStatesAndRecentCommitsWithoutWrites()
    {
        await InitializeAsync();
        await File.WriteAllTextAsync(Path.Combine(directory, "tracked.txt"), "initial");
        await GitAsync("add", "tracked.txt");
        await GitAsync("commit", "-m", "Premier commit français");
        for (var index = 1; index <= 11; index++)
        {
            await GitAsync("commit", "--allow-empty", "-m", $"Commit {index}");
        }

        var clean = await reader.ReadAsync(directory);
        Assert.Equal(ProjectGitStatus.Success, clean.Status);
        Assert.Equal("main", clean.Branch);
        Assert.Equal(0, clean.ChangedFiles);
        Assert.Equal(10, clean.Commits.Count);
        Assert.Equal("Commit 11", clean.Commits[0].Subject);
        Assert.Equal("Commit 2", clean.Commits[^1].Subject);
        Assert.All(clean.Commits, commit => Assert.Equal(40, commit.Hash.Length));

        await File.WriteAllTextAsync(Path.Combine(directory, "tracked.txt"), "modified");
        await File.WriteAllTextAsync(Path.Combine(directory, "untracked ; $file.txt"), "untracked");
        var before = Snapshot();
        var dirty = await reader.ReadAsync(directory);

        Assert.Equal(ProjectGitStatus.Success, dirty.Status);
        Assert.Equal(2, dirty.ChangedFiles);
        AssertSnapshot(before);
    }

    [Fact]
    public async Task HandlesUnbornBranchDetachedHeadAndRename()
    {
        await InitializeAsync();
        var unborn = await reader.ReadAsync(directory);
        Assert.Equal(ProjectGitStatus.Success, unborn.Status);
        Assert.Equal("main", unborn.Branch);
        Assert.Empty(unborn.Commits);

        await File.WriteAllTextAsync(Path.Combine(directory, "before.txt"), "text");
        await GitAsync("add", "before.txt");
        await GitAsync("commit", "-m", "Sujet accentué | séparateurs");
        await GitAsync("mv", "before.txt", "after.txt");
        var renamed = await reader.ReadAsync(directory);
        Assert.Equal(1, renamed.ChangedFiles);
        Assert.Equal("Sujet accentué | séparateurs", Assert.Single(renamed.Commits).Subject);
        await GitAsync("checkout", "--detach");
        var detached = await reader.ReadAsync(directory);
        Assert.Equal(ProjectGitStatus.Success, detached.Status);
        Assert.Equal("HEAD détachée", detached.Branch);
    }

    [Fact]
    public async Task RejectsMissingRelativeAndNonRepositoryDirectories()
    {
        Assert.Equal(ProjectGitStatus.InvalidPath, (await reader.ReadAsync("relative")).Status);
        Assert.Equal(ProjectGitStatus.InvalidPath, (await reader.ReadAsync(Path.Combine(directory, "missing"))).Status);
        Assert.Equal(ProjectGitStatus.NotRepository, (await reader.ReadAsync(directory)).Status);
    }

    [Fact]
    public async Task ReportsMissingGitAndRestoresPath()
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        try
        {
            Environment.SetEnvironmentVariable("PATH", directory);
            Assert.Equal(ProjectGitStatus.GitUnavailable, (await reader.ReadAsync(directory)).Status);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
        }
    }

    [Fact]
    public async Task BoundsOutputAndDurationAndPropagatesCancellation()
    {
        await InitializeAsync();
        await File.WriteAllTextAsync(Path.Combine(directory, new string('a', 100)), "text");
        var bounded = new LocalProjectGitReader(TimeSpan.FromSeconds(10), 64);
        var large = await bounded.ReadAsync(directory);
        Assert.Equal(ProjectGitStatus.OutputLimitExceeded, large.Status);
        Assert.Empty(large.Commits);

        var timed = new LocalProjectGitReader(TimeSpan.Zero, 262_144);
        Assert.Equal(ProjectGitStatus.TimedOut, (await timed.ReadAsync(directory)).Status);
        using var source = new CancellationTokenSource();
        var pending = reader.ReadAsync(directory, source.Token);
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task IgnoresAmbientRepositoryOverridesAndDisablesFsmonitor()
    {
        await InitializeAsync();
        await GitAsync("config", "core.fsmonitor", "a-helper-that-must-not-run");
        var before = Snapshot();
        var previous = Environment.GetEnvironmentVariable("GIT_DIR");
        try
        {
            Environment.SetEnvironmentVariable("GIT_DIR", Path.Combine(directory, "missing"));
            Assert.Equal(ProjectGitStatus.Success, (await reader.ReadAsync(directory)).Status);
            AssertSnapshot(before);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GIT_DIR", previous);
        }
    }

    [Fact]
    public async Task SupportsLinkedWorktrees()
    {
        await InitializeAsync();
        await GitAsync("commit", "--allow-empty", "-m", "Initial");
        var worktree = Path.Combine(directory, "linked");
        await GitAsync("worktree", "add", "-b", "linked-branch", worktree);
        var result = await reader.ReadAsync(worktree);
        Assert.Equal(ProjectGitStatus.Success, result.Status);
        Assert.Equal("linked-branch", result.Branch);
        Assert.Single(result.Commits);
    }

    private async Task InitializeAsync()
    {
        await GitAsync("init", "--initial-branch=main");
        await GitAsync("config", "user.name", "FrameForge Tests");
        await GitAsync("config", "user.email", "tests@frameforge.invalid");
        await GitAsync("config", "commit.gpgsign", "false");
        var hooks = Path.Combine(directory, "empty-hooks");
        Directory.CreateDirectory(hooks);
        await GitAsync("config", "core.hooksPath", hooks);
    }

    private async Task GitAsync(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in new[] { "-C", directory }.Concat(arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        await output;
        Assert.True(process.ExitCode == 0, await error);
    }

    private Dictionary<string, byte[]> Snapshot() =>
        Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes, StringComparer.Ordinal);

    private void AssertSnapshot(Dictionary<string, byte[]> before)
    {
        var after = Snapshot();
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        foreach (var (path, contents) in before)
        {
            Assert.Equal(contents, after[path]);
        }
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
