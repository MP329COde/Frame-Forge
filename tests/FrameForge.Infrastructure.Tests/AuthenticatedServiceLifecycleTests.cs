using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class AuthenticatedServiceLifecycleTests : IDisposable
{
    private const string Owner = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("ffsvc-tests-");

    public void Dispose() => root.Delete(true);

    [Theory]
    [InlineData("postgresql", "secret")]
    [InlineData("redis", "redis.conf")]
    public async Task UpGeneratesPasswordAndTransportsItOnlyThroughATemporaryOwnerFile(string service, string fileName)
    {
        var docker = new FakeDocker(root.FullName);
        var store = new MemorySecrets();
        var result = await NewLifecycle(docker, store).ExecuteAsync(service, "up", false, true, true);

        Assert.True(result.Success, result.Message);
        var password = Assert.Single(store.Values).Value;
        Assert.Matches("^[0-9a-f]{64}$", password);
        Assert.DoesNotContain(password, result.Message, StringComparison.Ordinal);
        Assert.All(docker.Commands, command => Assert.DoesNotContain(password, string.Join(' ', command), StringComparison.Ordinal));
        Assert.DoesNotContain(password, docker.Inspection(), StringComparison.Ordinal);
        Assert.True(docker.SecretFileMode600AtRun && docker.SecretDirectoryMode700AtRun);
        Assert.Equal(service == "redis" ? $"requirepass {password}\nsave \"\"\nappendonly no\n" : password, docker.SecretContentAtRun);
        Assert.EndsWith("/" + fileName, docker.SecretSourceAtRun, StringComparison.Ordinal);
        Assert.False(File.Exists(docker.SecretSourceAtRun));
        Assert.False(Directory.Exists(Path.GetDirectoryName(docker.SecretSourceAtRun)));
        var run = docker.RunArgs!;
        Assert.Contains("--read-only", run);
        Assert.Contains("--cap-drop", run);
        Assert.Contains("127.0.0.1:" + (service == "redis" ? "6379:6379/tcp" : "5432:5432/tcp"), run);
        Assert.DoesNotContain(run, argument => argument.StartsWith("POSTGRES_PASSWORD=", StringComparison.Ordinal));
        ContainerServiceLifecycle.ResolveVector("docker", ["--host", "unix:///var/run/docker.sock", .. run]);
    }

    [Fact]
    public async Task StoppedContainerIsRecreatedBecauseItsSecretFileIsGone()
    {
        var docker = new FakeDocker(root.FullName);
        var lifecycle = NewLifecycle(docker, new MemorySecrets());
        Assert.True((await lifecycle.ExecuteAsync("redis", "up", false, true, true)).Success);
        docker.Running = false;
        var runs = docker.Commands.Count(c => c.Contains("run"));

        var result = await lifecycle.ExecuteAsync("redis", "up", false, true, true);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain(docker.Commands, c => c.Contains("start"));
        Assert.Equal(runs + 1, docker.Commands.Count(c => c.Contains("run")));
    }

    [Theory]
    [InlineData("redis", "PONG")]
    [InlineData("postgresql", "psql-accepts")]
    public async Task UpRollsBackWhenAuthenticationIsNotEnforced(string service, string behaviour)
    {
        var docker = new FakeDocker(root.FullName) { Behaviour = behaviour };
        var store = new MemorySecrets();

        var result = await NewLifecycle(docker, store).ExecuteAsync(service, "up", false, true, true);

        Assert.False(result.Success);
        Assert.Empty(store.Values);
        Assert.False(docker.Exists);
        Assert.False(Directory.Exists(Path.GetDirectoryName(docker.SecretSourceAtRun)));
    }

    [Fact]
    public async Task ContainerThatDiesDuringInitializationIsRemovedAndReported()
    {
        var docker = new FakeDocker(root.FullName) { Behaviour = "dies" };
        var store = new MemorySecrets();

        var result = await NewLifecycle(docker, store).ExecuteAsync("postgresql", "up", false, true, true);

        Assert.False(result.Success);
        Assert.Contains("arrêté", result.Message);
        Assert.Empty(store.Values);
        Assert.False(docker.Exists);
    }

    [Fact]
    public async Task DownRemovesContainerAndSecret()
    {
        var docker = new FakeDocker(root.FullName);
        var store = new MemorySecrets();
        var lifecycle = NewLifecycle(docker, store);
        await lifecycle.ExecuteAsync("postgresql", "up", false, true, true);

        var result = await lifecycle.ExecuteAsync("postgresql", "down", false, true, false);

        Assert.True(result.Success, result.Message);
        Assert.False(docker.Exists);
        Assert.Empty(store.Values);
    }

    [Fact]
    public async Task ListReportsAuthenticatedServices()
    {
        var docker = new FakeDocker(root.FullName);
        var lifecycle = NewLifecycle(docker, new MemorySecrets());
        await lifecycle.ExecuteAsync("redis", "up", false, true, true);
        var list = await lifecycle.ListAsync();
        Assert.Equal("actif", list.Single(s => s.Id == "redis").State);
        Assert.Equal("absent", list.Single(s => s.Id == "postgresql").State);
    }

    [Fact]
    public async Task InspectionWithPlainPasswordEnvironmentOrForeignMountIsRefused()
    {
        var docker = new FakeDocker(root.FullName);
        var lifecycle = NewLifecycle(docker, new MemorySecrets());
        await lifecycle.ExecuteAsync("postgresql", "up", false, true, true);
        docker.InjectEnv = "POSTGRES_PASSWORD=leaked";
        Assert.False((await lifecycle.ExecuteAsync("postgresql", "down", false, true, false)).Success);
        docker.InjectEnv = null;
        docker.MountSource = "/etc/passwd";
        Assert.False((await lifecycle.ExecuteAsync("postgresql", "down", false, true, false)).Success);
    }

    [Theory]
    [InlineData("--env", "POSTGRES_PASSWORD=x")]
    [InlineData("--mount", "type=bind,source=/etc/passwd,target=/run/frameforge-secret,readonly")]
    [InlineData("--mount", "type=bind,source=/tmp/ffsvc-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/secret,readwrite,target=/run/frameforge-secret,readonly")]
    public async Task AllowListRejectsAlteredRunVectors(string option, string value)
    {
        var docker = new FakeDocker(root.FullName);
        await NewLifecycle(docker, new MemorySecrets()).ExecuteAsync("postgresql", "up", false, true, true);
        var run = docker.RunArgs!.ToList();
        var index = run.IndexOf(option);
        if (option == "--env")
        {
            run.InsertRange(index, [option, value]);
        }
        else
        {
            run[index + 1] = value;
        }

        Assert.Throws<ArgumentException>(() => ContainerServiceLifecycle.ResolveVector("docker", ["--host", "unix:///var/run/docker.sock", .. run]));
    }

    [ContainerServiceSmokeTheory]
    [InlineData("postgresql", "PGPASSWORD", "psql", "-h", "127.0.0.1", "-U", "postgres", "-w", "-tAc", "SELECT 'auth_ok'")]
    [InlineData("redis", "REDISCLI_AUTH", "redis-cli", "-h", "127.0.0.1", "ping")]
    public async Task OptionalDockerSmokeAuthenticatesWithoutExposingThePassword(string service, string variable, params string[] client)
    {
        var instance = "smoke-" + Guid.NewGuid().ToString("N")[..12];
        var store = new MemorySecrets();
        var lifecycle = new ContainerServiceLifecycle(instance, new FakeIdentity(), store);
        try
        {
            var up = await lifecycle.ExecuteAsync(service, "up", false, true, true);
            Assert.True(up.Success, up.Message);
            var password = Assert.Single(store.Values).Value;
            var name = $"frameforge-{Owner}-{instance}-{service}";
            Assert.DoesNotContain(password, Docker("inspect", name), StringComparison.Ordinal);
            var positive = Docker([variable, password], ["exec", "-e", variable, name, .. client]);
            Assert.Contains(service == "redis" ? "PONG" : "auth_ok", positive, StringComparison.Ordinal);
        }
        finally
        {
            Assert.True((await lifecycle.ExecuteAsync(service, "down", false, true, false)).Success);
        }
    }

    private static string Docker(params string[] arguments) => Docker([], arguments);

    private static string Docker(string[] environment, params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (environment.Length == 2)
        {
            info.Environment[environment[0]] = environment[1];
        }

        using var process = System.Diagnostics.Process.Start(info)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        return output;
    }

    private ContainerServiceLifecycle NewLifecycle(FakeDocker docker, MemorySecrets store) =>
        new(docker, "default", new FakeIdentity(), store, root.FullName, TimeSpan.Zero);

    private sealed class FakeIdentity : IContainerServiceIdentityStore
    {
        public string? Read() => Owner;
        public string Create() => Owner;
    }

    private sealed class MemorySecrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];
        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) { Values[key] = value; return Task.CompletedTask; }
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(Values.GetValueOrDefault(key));
        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) { Values.Remove(key); return Task.CompletedTask; }
    }

    private sealed class FakeDocker(string secretRoot) : ILocalDiagnosticCommandRunner
    {
        private static readonly string Id = new('c', 64);
        public List<string[]> Commands { get; } = [];
        public string[]? RunArgs { get; private set; }
        public bool Exists { get; private set; }
        public bool Running { get; set; }
        public string Behaviour { get; init; } = "";
        public string? InjectEnv { get; set; }
        public string? MountSource { get; set; }
        public string SecretSourceAtRun { get; private set; } = "";
        public string SecretContentAtRun { get; private set; } = "";
        public bool SecretFileMode600AtRun { get; private set; }
        public bool SecretDirectoryMode700AtRun { get; private set; }

        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            var tail = arguments.Skip(2).ToArray();
            Commands.Add(tail);
            DiagnosticCommandResult Ok(string output = "") => new(true, 0, output, "", "");
            switch (tail[0], tail[1])
            {
                case ("version", _): return Task.FromResult(Ok("29"));
                case ("image", "pull"): return Task.FromResult(Ok());
                case ("image", "inspect"):
                    return Task.FromResult(Ok(tail[^1].StartsWith("redis", StringComparison.Ordinal) ? """{"/data":{}}""" : """{"/var/lib/postgresql":{}}"""));
                case ("container", "ls"):
                    return Task.FromResult(Ok(Exists && !tail.Contains("status=created") && tail[5].EndsWith(RunArgs![6] + "$", StringComparison.Ordinal) ? Id : ""));
                case ("container", "run"):
                    RunArgs = tail;
                    Exists = Running = true;
                    var mount = tail[Array.IndexOf(tail, "--mount") + 1];
                    SecretSourceAtRun = mount.Split(',')[1]["source=".Length..];
                    MountSource = SecretSourceAtRun;
                    SecretContentAtRun = File.ReadAllText(SecretSourceAtRun);
                    SecretFileMode600AtRun = !OperatingSystem.IsWindows() && File.GetUnixFileMode(SecretSourceAtRun) == (UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    SecretDirectoryMode700AtRun = !OperatingSystem.IsWindows() && File.GetUnixFileMode(Path.GetDirectoryName(SecretSourceAtRun)!) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    Assert.StartsWith(secretRoot, SecretSourceAtRun, StringComparison.Ordinal);
                    return Task.FromResult(Ok(Id));
                case ("container", "inspect"): return Task.FromResult(Ok(Inspection()));
                case ("container", "stop"): Running = false; return Task.FromResult(Ok());
                case ("container", "rm"): Exists = false; return Task.FromResult(Ok());
                case ("container", "exec"):
                    if (Behaviour == "dies" && tail[3] == "pg_isready")
                    {
                        Running = false;
                        return Task.FromResult(new DiagnosticCommandResult(true, 2, "", "no response", ""));
                    }

                    return Task.FromResult(tail[3] switch
                    {
                        "pg_isready" => Ok(),
                        "psql" when Behaviour == "psql-accepts" => Ok("1"),
                        "psql" => new DiagnosticCommandResult(true, 2, "", "fe_sendauth: no password supplied", ""),
                        _ => Ok(Behaviour == "PONG" ? "PONG\n" : "NOAUTH Authentication required.\n")
                    });
            }

            throw new InvalidOperationException("Commande inattendue : " + string.Join(' ', tail));
        }

        public string Inspection()
        {
            var args = RunArgs!;
            string[] Values(string option) => args.Select((a, i) => (a, i)).Where(x => x.a == option).Select(x => args[x.i + 1]).ToArray();
            var ports = Values("--publish").ToDictionary(
                p => p.Split(':')[2], p => new[] { new { HostIp = "127.0.0.1", HostPort = p.Split(':')[1] } });
            var image = args[Array.IndexOf(args, Values("--publish")[0]) + 1];
            var env = Values("--env").Concat(["PATH=/bin"]).Concat(InjectEnv is null ? [] : [InjectEnv]).ToArray();
            var cmd = args.Skip(Array.IndexOf(args, image) + 1).ToArray();
            var mount = Values("--mount").Single();
            return JsonSerializer.Serialize(new[]
            {
                new
                {
                    Id,
                    Name = "/" + args[Array.IndexOf(args, "--name") + 1],
                    Config = new
                    {
                        Image = image,
                        User = Values("--user")[0],
                        Env = env,
                        Cmd = cmd,
                        Labels = Values("--label").Select(l => l.Split('=', 2)).ToDictionary(l => l[0], l => l[1])
                    },
                    Mounts = new[] { new { Type = "bind", Source = MountSource, Destination = mount.Split("target=")[1].Split(',')[0], RW = false } },
                    HostConfig = new
                    {
                        NetworkMode = "bridge",
                        ReadonlyRootfs = true,
                        Privileged = false,
                        CapAdd = (string[]?)null,
                        CapDrop = new[] { "ALL" },
                        SecurityOpt = new[] { "no-new-privileges=true" },
                        Tmpfs = Values("--tmpfs").Select(t => t.Split(':', 2)).ToDictionary(t => t[0], t => t[1]),
                        PortBindings = ports
                    },
                    NetworkSettings = new { Networks = new Dictionary<string, object> { ["bridge"] = new { } } },
                    State = new { Running }
                }
            });
        }
    }
}
