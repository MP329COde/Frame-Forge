using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace FrameForge.Infrastructure;

public enum ProjectGitStatus
{
    Success,
    InvalidPath,
    GitUnavailable,
    NotRepository,
    Failed,
    TimedOut,
    OutputLimitExceeded
}

public sealed record ProjectGitCommit(string Hash, string Subject)
{
    public string ShortHash => Hash[..Math.Min(8, Hash.Length)];
}

public sealed record ProjectGitResult(
    ProjectGitStatus Status,
    string Branch,
    int ChangedFiles,
    IReadOnlyList<ProjectGitCommit> Commits);

public sealed class LocalProjectGitReader
{
    private readonly TimeSpan timeout;
    private readonly int maximumOutputLength;

    public LocalProjectGitReader() : this(TimeSpan.FromSeconds(10), 262_144) { }

    internal LocalProjectGitReader(TimeSpan timeout, int maximumOutputLength)
    {
        this.timeout = timeout;
        this.maximumOutputLength = maximumOutputLength;
    }

    public async Task<ProjectGitResult> ReadAsync(string projectDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = new CancellationTokenSource(timeout);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            if (string.IsNullOrWhiteSpace(projectDirectory) || !Path.IsPathFullyQualified(projectDirectory))
            {
                return Result(ProjectGitStatus.InvalidPath);
            }

            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDirectory));
            for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
            {
                if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return Result(ProjectGitStatus.InvalidPath);
                }
            }

            var repository = await RunAsync(path, ["rev-parse", "--is-inside-work-tree"], source);
            if (repository.ExitCode != 0 || repository.Output.Trim() != "true")
            {
                return Result(ProjectGitStatus.NotRepository);
            }

            var branch = await RunAsync(path, ["symbolic-ref", "--quiet", "--short", "HEAD"], source);
            if (branch.ExitCode is not (0 or 1))
            {
                return Result(ProjectGitStatus.Failed);
            }

            var state = await RunAsync(path, ["status", "--porcelain=v1", "-z", "--untracked-files=normal"], source);
            if (state.ExitCode != 0)
            {
                return Result(ProjectGitStatus.Failed);
            }

            var changedFiles = 0;
            var entries = state.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            for (var index = 0; index < entries.Length; index++)
            {
                if (entries[index].Length < 4)
                {
                    return Result(ProjectGitStatus.Failed);
                }

                changedFiles++;
                if (entries[index][0] is 'R' or 'C' || entries[index][1] is 'R' or 'C')
                {
                    index++; // Porcelain -z emits a second path for renames and copies.
                }
            }

            var head = await RunAsync(path, ["rev-parse", "--verify", "--quiet", "HEAD"], source);
            var commits = new List<ProjectGitCommit>();
            if (head.ExitCode == 0)
            {
                var log = await RunAsync(path,
                    ["log", "--max-count=10", "--no-show-signature", "--no-patch", "--encoding=UTF-8", "--format=%H%x00%s%x00", "HEAD", "--"],
                    source);
                if (log.ExitCode != 0)
                {
                    return Result(ProjectGitStatus.Failed);
                }

                var fields = log.Output.Split('\0');
                for (var index = 0; index + 1 < fields.Length; index += 2)
                {
                    commits.Add(new ProjectGitCommit(fields[index].Trim(), fields[index + 1]));
                }
            }
            else if (head.ExitCode != 1 || branch.ExitCode != 0)
            {
                return Result(ProjectGitStatus.Failed);
            }

            return new(ProjectGitStatus.Success,
                branch.ExitCode == 1 ? "HEAD détachée" : branch.Output.Trim(), changedFiles, commits);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OutputLimitException)
        {
            return Result(ProjectGitStatus.OutputLimitExceeded);
        }
        catch (OperationCanceledException)
        {
            return Result(ProjectGitStatus.TimedOut);
        }
        catch (Win32Exception)
        {
            return Result(ProjectGitStatus.GitUnavailable);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or InvalidOperationException or System.Security.SecurityException)
        {
            return Result(ProjectGitStatus.Failed);
        }
    }

    private async Task<(int ExitCode, string Output)> RunAsync(
        string path, string[] arguments, CancellationTokenSource source)
    {
        source.Token.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in new[]
        {
            "--no-pager", "--no-optional-locks", "--no-replace-objects",
            "-c", "core.fsmonitor=false", "-c", "core.untrackedCache=false",
            "-c", "status.submoduleSummary=false", "-C", path
        }.Concat(arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }

        // Ambient Git overrides must not redirect the probe to another repository or enable helpers.
        foreach (var key in startInfo.Environment.Keys.Where(key => key.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            startInfo.Environment.Remove(key);
        }

        startInfo.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        startInfo.Environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
        startInfo.Environment["GIT_NO_LAZY_FETCH"] = "1";
        startInfo.Environment["GIT_CEILING_DIRECTORIES"] = Directory.GetParent(path)?.FullName ?? path;
        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new Win32Exception();
        }

        var output = ReadBoundedAsync(process.StandardOutput, source);
        var error = ReadBoundedAsync(process.StandardError, source);
        try
        {
            await Task.WhenAll(output, error, process.WaitForExitAsync(source.Token)).ConfigureAwait(false);
            return (process.ExitCode, await output.ConfigureAwait(false));
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                }

                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                try
                {
                    await process.WaitForExitAsync(cleanup.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
            }
        }
    }

    private async Task<string> ReadBoundedAsync(StreamReader reader, CancellationTokenSource source)
    {
        var output = new StringBuilder();
        var buffer = new char[4096];
        while (true)
        {
            var count = await reader.ReadAsync(buffer.AsMemory(), source.Token).ConfigureAwait(false);
            if (count == 0)
            {
                return output.ToString();
            }

            if (output.Length + count > maximumOutputLength)
            {
                source.Cancel();
                throw new OutputLimitException();
            }

            output.Append(buffer, 0, count);
        }
    }

    private static ProjectGitResult Result(ProjectGitStatus status) => new(status, string.Empty, 0, []);

    private sealed class OutputLimitException : IOException;
}
