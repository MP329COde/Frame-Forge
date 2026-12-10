using System.CommandLine;
using System.Net;
using FrameForge.Cli;
using FrameForge.Infrastructure;

namespace FrameForge.Cli.Tests;

public sealed class OfficialToolVersionCommandsTests
{
    [Fact]
    public async Task NetworkRequiresExplicitFlag()
    {
        var handler = new FakeHandler();
        var runner = new FakeRunner();
        var command = OfficialToolVersionCommands.Create(new LocalEnvironmentDoctor(runner),
            new OfficialToolVersionService(new HttpClient(handler)));
        Assert.Equal(2, await command.Parse([]).InvokeAsync());
        Assert.Equal(0, handler.Count);
        Assert.Equal(0, runner.Count);

        Assert.Equal(0, await command.Parse(["--allow-network", "--json"]).InvokeAsync());
        Assert.Equal(3, handler.Count);
        Assert.True(runner.Count > 0);
    }

    private sealed class FakeRunner : ILocalDiagnosticCommandRunner
    {
        public int Count { get; private set; }

        public Task<DiagnosticCommandResult> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Count++;
            return Task.FromResult(new DiagnosticCommandResult(false, null, "", "", "indisponible"));
        }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            var json = request.RequestUri!.Host switch
            {
                "builds.dotnet.microsoft.com" => """{"releases-index":[{"latest-sdk":"10.0.100"}]}""",
                "nodejs.org" => """[{"version":"v24.0.0"}]""",
                _ => """{"version":"11.0.0"}"""
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
