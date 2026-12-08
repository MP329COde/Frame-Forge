using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ProjectDescriptionAnalyzerTests
{
    [Fact]
    public void Analyze_RecommendsReactAndAspNetForWebApiDescription()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze(
            "Je veux une application web avec une API en ASP.NET.");

        Assert.Equal(["react", "asp-net-core"], analysis.Recommendations.Select(item => item.FrameworkId));
    }

    [Fact]
    public void Analyze_RespectsDockerNegation()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze(
            "Je veux une application web sans Docker avec une base PostgreSQL.");

        Assert.Equal(DockerIntent.Excluded, analysis.DockerIntent);
    }

    [Fact]
    public void Analyze_DetectsRequestedDockerAndDesktopFramework()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze(
            "Créer une application de bureau avec Docker.");

        Assert.Equal(DockerIntent.Requested, analysis.DockerIntent);
        Assert.Equal("avalonia", Assert.Single(analysis.Recommendations).FrameworkId);
    }

    [Fact]
    public void Analyze_DoesNotMatchFrameworkNamesInsideLargerWords()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze("Une interface réactive pour le suivi des tâches.");

        Assert.Empty(analysis.Recommendations);
        Assert.Equal(DockerIntent.NotMentioned, analysis.DockerIntent);
    }
}
