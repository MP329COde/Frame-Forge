using System.Text.Json;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class ContainerServiceSmokeFactAttribute : FactAttribute
{
    public ContainerServiceSmokeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("FRAMEFORGE_SERVICE_SMOKE") != "1")
        {
            Skip = "Définir FRAMEFORGE_SERVICE_SMOKE=1 pour autoriser le test Docker et son téléchargement.";
        }
    }
}

public sealed class ContainerServiceSmokeTheoryAttribute : TheoryAttribute
{
    public ContainerServiceSmokeTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("FRAMEFORGE_SERVICE_SMOKE") != "1")
        {
            Skip = "Définir FRAMEFORGE_SERVICE_SMOKE=1 pour autoriser le test Docker et son téléchargement.";
        }
    }
}

public sealed class ContainerServiceLifecycleTests
{
    private const string Id = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Owner = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public async Task ConsentAndSimulationNeverInvokeDocker()
    {
        var runner = new FakeRunner();
        var lifecycle = NewLifecycle(runner);
        Assert.True((await lifecycle.ExecuteAsync("mailpit", "up", true, false, false)).Success);
        Assert.False((await lifecycle.ExecuteAsync("mailpit", "up", false, true, false)).Success);
        Assert.False((await lifecycle.ExecuteAsync("mailpit", "down", false, false, false)).Success);
        Assert.True((await lifecycle.ExecuteAsync("postgresql", "up", true, false, false)).Success);
        Assert.False((await lifecycle.ExecuteAsync("redis", "up", false, true, false)).Success);
        Assert.Throws<ArgumentException>(() => lifecycle.Describe("minio", "up"));
        Assert.Empty(runner.Commands);
    }

    [Fact]
    public async Task FailedRunRemovesOnlyTheStrandedCreatedContainerOfThisProfile()
    {
        var runner = new FakeRunner("", "", "null") { FailRun = true };
        var lifecycle = NewLifecycle(runner);

        var result = await lifecycle.ExecuteAsync("mailpit", "up", false, true, true);

        Assert.False(result.Success);
        Assert.Contains("port is already allocated", result.Message);
        Assert.All(runner.StrandedCleanup, command => Assert.DoesNotContain("--force", command));
    }

    [Fact]
    public async Task DownRemovesAStrandedCreatedContainerBeforeManagingTheService()
    {
        var runner = new FakeRunner("") { StrandedId = Id };

        var result = await NewLifecycle(runner).ExecuteAsync("mailpit", "down", false, true, false);

        Assert.True(result.Success, result.Message);
        Assert.Contains(runner.StrandedCleanup, command => command.Contains("rm") && command.Contains(Id));
        Assert.Contains(runner.StrandedCleanup, command =>
            command.Any(argument => argument.StartsWith("label=", StringComparison.Ordinal)) && command.Contains("status=created"));
    }

    [Fact]
    public async Task UpPullsPinnedImageChecksVolumesAndBindsOnlyLoopback()
    {
        var runner = new FakeRunner("", "", "null", Id, Id, Inspection());
        var lifecycle = NewLifecycle(runner);

        var result = await lifecycle.ExecuteAsync("mailpit", "up", false, true, true);

        Assert.True(result.Success, result.Message);
        Assert.Equal(6, runner.Commands.Count);
        Assert.All(runner.Commands, command => Assert.Equal(["--host", "unix:///var/run/docker.sock"], command.Take(2)));
        var run = runner.Commands[3];
        Assert.Contains("127.0.0.1:1025:1025/tcp", run);
        Assert.Contains("127.0.0.1:8025:8025/tcp", run);
        Assert.Contains("--pull", run);
        Assert.Contains("never", run);
        Assert.Contains("10001:10001", run);
        Assert.Contains("--read-only", run);
        Assert.Contains("/tmp:rw,noexec,nosuid,nodev,size=16m,mode=1777", run);
        Assert.Contains("no-new-privileges=true", run);
        Assert.Contains("ALL", run);
        Assert.Contains("bridge", run);
        Assert.Equal(LocalServiceCatalog.Find("mailpit")!.Image, run[^1]);
    }

    [Fact]
    public async Task ImageWithVolumesIsNotRun()
    {
        var runner = new FakeRunner("", "", """{"/data":{}}""");
        var result = await NewLifecycle(runner).ExecuteAsync("mailpit", "up", false, true, true);
        Assert.False(result.Success);
        Assert.Contains("volumes", result.Message);
        Assert.DoesNotContain(runner.Commands, c => c.Contains("run"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ForeignOrMountedContainersCannotBeManaged(bool owner, bool mounted)
    {
        var runner = new FakeRunner(Id, Inspection(owner: owner, mounted: mounted));
        var result = await NewLifecycle(runner).ExecuteAsync("mailpit", "down", false, true, false);
        Assert.False(result.Success);
        Assert.Contains("refusée", result.Message);
        Assert.Equal(2, runner.Commands.Count);
    }

    [Fact]
    public async Task PublicPortOrInvalidInspectionIsRejectedBeforeMutation()
    {
        var inspection = Inspection().Replace("127.0.0.1", "0.0.0.0", StringComparison.Ordinal);
        var runner = new FakeRunner(Id, inspection);
        var result = await NewLifecycle(runner).ExecuteAsync("mailpit", "down", false, true, false);
        Assert.False(result.Success);
        Assert.Equal(2, runner.Commands.Count);
    }

    [Theory]
    [InlineData("\"NetworkMode\":\"bridge\"", "\"NetworkMode\":\"host\"")]
    [InlineData("\"Networks\":{\"bridge\":{}}", "\"Networks\":{\"bridge\":{},\"other\":{}}")]
    [InlineData("\"ReadonlyRootfs\":true", "\"ReadonlyRootfs\":false")]
    [InlineData("\"Privileged\":false", "\"Privileged\":true")]
    [InlineData("\"CapAdd\":null", "\"CapAdd\":[\"SYS_ADMIN\"]")]
    [InlineData("\"User\":\"10001:10001\"", "\"User\":\"0:0\"")]
    [InlineData("\"CapDrop\":[\"ALL\"]", "\"CapDrop\":[]")]
    [InlineData("\"SecurityOpt\":[\"no-new-privileges=true\"]", "\"SecurityOpt\":[]")]
    [InlineData("size=16m", "size=1g")]
    public async Task InsecureContainerIsNeverManaged(string original, string replacement)
    {
        var inspection = Inspection().Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(Inspection(), inspection);
        var runner = new FakeRunner(Id, inspection);
        var result = await NewLifecycle(runner).ExecuteAsync("mailpit", "down", false, true, false);
        Assert.False(result.Success);
        Assert.Equal(2, runner.Commands.Count);
    }

    [Fact]
    public async Task StoppedOwnedContainerIsStartedByImmutableId()
    {
        var inspection = Inspection().Replace("\"Running\":true", "\"Running\":false", StringComparison.Ordinal);
        var runner = new FakeRunner(Id, inspection, "");
        var result = await NewLifecycle(runner).ExecuteAsync("mailpit", "up", false, true, true);
        Assert.True(result.Success, result.Message);
        Assert.Equal(["container", "start", Id], runner.Commands[2].Skip(2));
    }

    [Fact]
    public async Task DownUsesVerifiedImmutableIdAndNeverDeletesVolumes()
    {
        var runner = new FakeRunner(Id, Inspection(), "", "");
        var result = await NewLifecycle(runner).ExecuteAsync("mailpit", "down", false, true, false);
        Assert.True(result.Success, result.Message);
        Assert.Equal(["container", "stop", "--time", "10", Id], runner.Commands[2].Skip(2));
        Assert.Equal(["container", "rm", Id], runner.Commands[3].Skip(2));
    }

    [Fact]
    public async Task ListReportsActualStatusAndLogsAreBounded()
    {
        var runner = new FakeRunner("", "", Id, Inspection(), Id, Inspection(), "messages");
        var lifecycle = NewLifecycle(runner);
        var list = await lifecycle.ListAsync();
        Assert.Equal("actif", list.Single(s => s.Id == "mailpit").State);
        Assert.Equal("absent", list.Single(s => s.Id == "postgresql").State);
        var result = await lifecycle.ExecuteAsync("mailpit", "logs", false, false, false);
        Assert.Equal("messages", result.Message);
        Assert.Equal(["container", "logs", "--tail", "200", Id], runner.Commands[^1].Skip(2));
    }

    [ContainerServiceSmokeFact]
    public async Task OptionalDockerSmokeUsesAndCleansAnIsolatedInstance()
    {
        var instance = Environment.GetEnvironmentVariable("FRAMEFORGE_SMOKE_INSTANCE")
            ?? "smoke-" + Guid.NewGuid().ToString("N")[..12];
        var lifecycle = new ContainerServiceLifecycle(instance, new FakeIdentity());
        try
        {
            var up = await lifecycle.ExecuteAsync("mailpit", "up", false, true, true);
            Assert.True(up.Success, up.Message);
            var list = await lifecycle.ListAsync();
            Assert.Equal("actif", list.Single(s => s.Id == "mailpit").State);
            var logs = await lifecycle.ExecuteAsync("mailpit", "logs", false, false, false);
            Assert.True(logs.Success, logs.Message);
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var response = await client.GetAsync("http://127.0.0.1:8025/");
            Assert.True(response.IsSuccessStatusCode);
        }
        finally
        {
            var down = await lifecycle.ExecuteAsync("mailpit", "down", false, true, false);
            Assert.True(down.Success, down.Message);
        }
    }

    private static string Inspection(bool owner = true, bool mounted = false) => JsonSerializer.Serialize(new[]
    {
        new
        {
            Id,
            Name = $"/frameforge-{Owner}-default-mailpit",
            Config = new
            {
                Image = LocalServiceCatalog.Find("mailpit")!.Image,
                User = "10001:10001",
                Labels = new Dictionary<string, string>
                {
                    ["org.frameforge.owner"] = owner ? "frameforge-local-v2:" + Owner : "other",
                    ["org.frameforge.service"] = "mailpit"
                }
            },
            Mounts = mounted ? new[] { new { Name = "foreign" } } : [],
            HostConfig = new
            {
                NetworkMode = "bridge",
                ReadonlyRootfs = true,
                Privileged = false,
                CapAdd = (string[]?)null,
                CapDrop = new[] { "ALL" },
                SecurityOpt = new[] { "no-new-privileges=true" },
                Tmpfs = new Dictionary<string, string> { ["/tmp"] = "rw,noexec,nosuid,nodev,size=16m,mode=1777" },
                PortBindings = new Dictionary<string, object>
                {
                    ["1025/tcp"] = new[] { new { HostIp = "127.0.0.1", HostPort = "1025" } },
                    ["8025/tcp"] = new[] { new { HostIp = "127.0.0.1", HostPort = "8025" } }
                }
            },
            NetworkSettings = new { Networks = new Dictionary<string, object> { ["bridge"] = new { } } },
            State = new { Running = true }
        }
    });

    private static ContainerServiceLifecycle NewLifecycle(FakeRunner runner) => new(runner, identityStore: new FakeIdentity());

    private sealed class FakeIdentity : IContainerServiceIdentityStore
    {
        public string? Read() => Owner;
        public string Create() => Owner;
    }

    private sealed class FakeRunner(params string[] responses) : ILocalDiagnosticCommandRunner
    {
        private readonly Queue<string> responses = new(responses);
        public List<string[]> Commands { get; } = [];
        public List<string[]> StrandedCleanup { get; } = [];
        public string StrandedId { get; init; } = "";
        public bool FailRun { get; init; }

        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Assert.Equal("docker", executable);
            if (arguments.Contains("status=created"))
            {
                StrandedCleanup.Add(arguments.ToArray());
                return Task.FromResult(new DiagnosticCommandResult(true, 0, StrandedId, "", ""));
            }

            if (StrandedCleanup.Count > 0 && arguments.Contains("rm") && arguments.Contains(StrandedId))
            {
                StrandedCleanup.Add(arguments.ToArray());
                return Task.FromResult(new DiagnosticCommandResult(true, 0, "", "", ""));
            }

            if (FailRun && arguments.Contains("run"))
            {
                Commands.Add(arguments.ToArray());
                return Task.FromResult(new DiagnosticCommandResult(true, 125, "", "port is already allocated", ""));
            }

            Commands.Add(arguments.ToArray());
            return Task.FromResult(new DiagnosticCommandResult(true, 0, responses.Dequeue(), "", ""));
        }
    }
}
