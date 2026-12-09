using System.Diagnostics;
using System.Text;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalProjectScriptRunnerTests : IDisposable
{
    private readonly string directory = Path.Combine(Environment.CurrentDirectory, $"scripts-runner-test-{Guid.NewGuid():N}");

    public LocalProjectScriptRunnerTests() => Directory.CreateDirectory(directory);

    [Fact]
    public async Task RunDotnetStreamsOutputAndCancellationStopsChild()
    {
        await File.WriteAllTextAsync(Path.Combine(directory, "Demo.csproj"),
            """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
        await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"),
            """
            System.Console.WriteLine($"POLICY:{System.Environment.GetEnvironmentVariable("DOTNET_GENERATE_ASPNET_CERTIFICATE")}:{System.Environment.GetEnvironmentVariable("DOTNET_ADD_GLOBAL_TOOLS_TO_PATH")}");
            System.Console.WriteLine($"READY:{System.Environment.ProcessId}");
            await System.Threading.Tasks.Task.Delay(-1);
            """);
        var restore = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, UseShellExecute = false };
        restore.Environment["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
        restore.Environment["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false";
        restore.ArgumentList.Add("restore");
        restore.ArgumentList.Add("Demo.csproj");
        using (var process = Process.Start(restore)!)
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            Assert.Equal(0, process.ExitCode);
        }

        using var output = new ReadyWriter();
        using var cancellation = new CancellationTokenSource();
        var run = new LocalProjectScriptRunner().RunDotnetAsync(
            "run", directory, output, TextWriter.Null, cancellation.Token);
        try
        {
            var pid = await output.Ready.Task.WaitAsync(TimeSpan.FromSeconds(60));
            Assert.Equal("POLICY:false:false", output.Policy);
            Assert.False(run.IsCompleted);
            using var child = Process.GetProcessById(pid);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(15)));
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            cancellation.Cancel();
            try
            {
                await run.WaitAsync(TimeSpan.FromSeconds(15));
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    [Fact]
    public async Task DotnetOnlyRunnerRejectsVite()
    {
        await File.WriteAllTextAsync(Path.Combine(directory, "package.json"),
            """{"devDependencies":{"vite":"1.0.0"}}""");
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new LocalProjectScriptRunner().RunDotnetAsync("run", directory, TextWriter.Null, TextWriter.Null));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private sealed class ReadyWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public TaskCompletionSource<int> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string? Policy { get; private set; }

        public override void WriteLine(string? value)
        {
            if (value is not null && value.StartsWith("POLICY:", StringComparison.Ordinal))
            {
                Policy = value;
            }
            if (value is not null && value.StartsWith("READY:", StringComparison.Ordinal)
                && int.TryParse(value["READY:".Length..], out var pid))
            {
                Ready.TrySetResult(pid);
            }
        }
    }
}
