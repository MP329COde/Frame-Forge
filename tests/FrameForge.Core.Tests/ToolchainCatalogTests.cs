using System.Text;
using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ToolchainCatalogTests
{
    private const string Sha = "0c41bdc6d7fb9aa87d07a6e2dbac8584bc0ef76d59a2bfab625a83fe36917b80";

    [Fact]
    public void EmbeddedMatrixLoadsAndCoversRequestedToolsOnEverySystem()
    {
        var catalog = ToolchainCatalog.LoadEmbedded();
        foreach (var id in new[] { "dotnet-sdk", "node", "yarn", "pnpm", "bun", "deno", "python", "uv", "pip", "rust", "go", "java", "php", "composer", "git", "docker", "podman", "homebrew", "winget", "nvm", "fnm", "volta", "corepack" })
        {
            Assert.NotNull(catalog.FindTool(id));
        }

        Assert.Contains(catalog.Tools.Single(t => t.Id == "node").Methods, m => m.Id == "nvm");
        Assert.Contains(catalog.Tools.Single(t => t.Id == "node").Methods, m => m.Category == ToolchainMethodCategory.OfficialPackage);
    }

    [Fact]
    public void EveryDownloadIsHttpsOfficialHostAndPinnedByHash()
    {
        var steps = ToolchainCatalog.LoadEmbedded().Tools.SelectMany(t => t.Methods).SelectMany(m => m.Steps)
            .Where(step => step.Kind is ToolchainStepKind.DownloadScript or ToolchainStepKind.DownloadBinary).ToArray();
        Assert.NotEmpty(steps);
        foreach (var step in steps)
        {
            var uri = new Uri(step.Url!);
            Assert.Equal("https", uri.Scheme);
            Assert.Contains(uri.Host, ToolchainCatalog.AllowedDownloadHosts);
            Assert.Matches("^[0-9a-f]{64}$", step.Sha256!);
            Assert.DoesNotContain("latest", step.Url!, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void NoAutomatedStepCarriesInterpolationOrShellMetacharacters()
    {
        foreach (var method in ToolchainCatalog.LoadEmbedded().Tools.SelectMany(t => t.Methods))
        {
            Assert.True(method.Admin != ToolchainAdminLevel.Required || !method.IsAutomated, method.Id);
            foreach (var step in method.Steps)
            {
                foreach (var argument in step.Arguments)
                {
                    Assert.False(new[] { ";", "|", "&", "$", "`", "{" }.Any(forbidden => argument.Contains(forbidden, StringComparison.Ordinal)), argument);
                }

                if (step.Kind == ToolchainStepKind.Shell)
                {
                    Assert.DoesNotMatch(@"\$[0-9@*]|\$\(|`", step.Script!);
                    Assert.Empty(step.Arguments);
                }
            }
        }
    }

    [Fact]
    public void ManualMethodsAreHonestlyRankedAndEveryMethodDeclaresItsImpact()
    {
        foreach (var method in ToolchainCatalog.LoadEmbedded().Tools.SelectMany(t => t.Methods))
        {
            Assert.Equal(!method.IsAutomated, method.Rank == ToolchainMethodRank.Manual);
            Assert.NotEmpty(method.Modifies);
            Assert.False(string.IsNullOrWhiteSpace(method.Uninstall));
            Assert.StartsWith("https://", method.OfficialUrl, StringComparison.Ordinal);
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", method.VerifiedOn);
        }
    }

    public static TheoryData<string, string> InvalidMatrices => new()
    {
        { "http", Method(Step("download-script", "\"url\":\"http://raw.githubusercontent.com/a\",\"sha256\":\"" + Sha + "\",\"interpreter\":\"bash\",\"networkHosts\":[\"raw.githubusercontent.com\"]")) },
        { "host", Method(Step("download-script", "\"url\":\"https://evil.example/a.sh\",\"sha256\":\"" + Sha + "\",\"interpreter\":\"bash\",\"networkHosts\":[\"evil.example\"]")) },
        { "hash", Method(Step("download-script", "\"url\":\"https://raw.githubusercontent.com/a\",\"interpreter\":\"bash\",\"networkHosts\":[\"raw.githubusercontent.com\"]")) },
        { "badhash", Method(Step("download-script", "\"url\":\"https://raw.githubusercontent.com/a\",\"sha256\":\"abc\",\"interpreter\":\"bash\",\"networkHosts\":[\"raw.githubusercontent.com\"]")) },
        { "exe", Method(Step("exec", "\"executable\":\"rm\",\"arguments\":[\"-rf\",\"x\"],\"networkHosts\":[\"a.example\"]")) },
        { "interp", Method(Step("exec", "\"executable\":\"brew\",\"arguments\":[\"install\",\"$HOME\"],\"networkHosts\":[\"a.example\"]")) },
        { "chain", Method(Step("exec", "\"executable\":\"brew\",\"arguments\":[\"install\",\"a;b\"],\"networkHosts\":[\"a.example\"]")) },
        { "shellpos", Method(Step("shell", "\"script\":\"nvm install $1\",\"networkHosts\":[\"a.example\"]")) },
        { "admin", Method(Step("exec", "\"executable\":\"brew\",\"arguments\":[\"install\",\"a\"],\"networkHosts\":[\"a.example\"]"), admin: "required") },
        { "env", Method(Step("exec", "\"executable\":\"brew\",\"arguments\":[\"install\",\"a\"],\"environment\":{\"LD_PRELOAD\":\"x\"},\"networkHosts\":[\"a.example\"]")) },
    };

    [Theory]
    [MemberData(nameof(InvalidMatrices))]
    public void RejectsUnsafeMatrices(string name, string json)
    {
        Assert.NotNull(name);
        Assert.Throws<InvalidDataException>(() => ToolchainCatalog.Load(new MemoryStream(Encoding.UTF8.GetBytes(json))));
    }

    [Fact]
    public void AcceptsAMinimalValidMatrix()
    {
        var json = Method(Step("exec", "\"executable\":\"brew\",\"arguments\":[\"install\",\"node\"],\"networkHosts\":[\"formulae.brew.sh\"]"));
        var catalog = ToolchainCatalog.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        Assert.True(catalog.FindMethod("t", "m", ToolchainOs.Macos)!.IsAutomated);
    }

    private static string Step(string kind, string body) =>
        "{\"kind\":\"" + kind + "\",\"description\":\"d\"," + body + "}";

    private static string Method(string step, string admin = "none") =>
        "{\"schemaVersion\":1,\"verifiedOn\":\"2026-12-15\",\"tools\":[{\"id\":\"t\",\"name\":\"T\",\"kind\":\"runtime\",\"purpose\":\"p\",\"checkNames\":[\"T\"],\"officialUrl\":\"https://a.example\",\"methods\":[{\"id\":\"m\",\"label\":\"l\",\"summary\":\"s\",\"category\":\"official-package\",\"rank\":\"recommended\",\"os\":\"macos\",\"admin\":\""
        + admin + "\",\"network\":true,\"modifies\":[\"x\"],\"estimatedMinutes\":1,\"uninstall\":\"u\",\"officialUrl\":\"https://a.example\",\"verifiedOn\":\"2026-12-15\",\"steps\":[" + step + "]}]}]}";
}
