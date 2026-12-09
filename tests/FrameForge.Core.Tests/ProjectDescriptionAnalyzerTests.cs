using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ProjectDescriptionAnalyzerTests
{
    [Theory]
    [InlineData("Créer un jeu vidéo 2D", ProjectType.Game)]
    [InlineData("Une application mobile Android", ProjectType.Mobile)]
    [InlineData("Une application de bureau", ProjectType.Desktop)]
    [InlineData("Un outil CLI pour les développeurs", ProjectType.CommandLine)]
    [InlineData("Un tableau de bord de données", ProjectType.Data)]
    [InlineData("Un pipeline CI/CD pour le déploiement", ProjectType.DevOps)]
    [InlineData("Une API REST", ProjectType.Api)]
    [InlineData("Un site web accessible", ProjectType.Website)]
    [InlineData("Une application full-stack", ProjectType.FullStack)]
    public void Analyze_RecognizesProjectTypes(string description, ProjectType expectedType)
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze(description);

        Assert.Contains(expectedType, analysis.ProjectTypes);
    }

    [Fact]
    public void Analyze_RecognizesFullStackWhenWebAndApiAreBothRequested()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze("Un site web avec une API");

        Assert.Contains(ProjectType.Website, analysis.ProjectTypes);
        Assert.Contains(ProjectType.Api, analysis.ProjectTypes);
        Assert.Contains(ProjectType.FullStack, analysis.ProjectTypes);
    }

    [Fact]
    public void Analyze_ReturnsNoProjectTypeWhenNoTypeKeywordsAreRecognized()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze("Un outil utile pour mon équipe.");

        Assert.Empty(analysis.ProjectTypes);
    }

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
