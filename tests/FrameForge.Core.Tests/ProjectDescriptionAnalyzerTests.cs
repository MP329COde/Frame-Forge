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
    public void Analyze_RecognizesEveryFrameworkNameInTheCatalog()
    {
        var catalog = FrameworkCatalog.LoadEmbedded();

        foreach (var framework in catalog.Frameworks)
        {
            var analysis = ProjectDescriptionAnalyzer.Analyze(framework.Name, catalog);

            Assert.Contains(
                framework.Id,
                analysis.Recommendations.Select(recommendation => recommendation.FrameworkId));
        }
    }

    [Theory]
    [InlineData("Une interface Next.js", "nextjs")]
    [InlineData("Un client React Native", "react-native")]
    [InlineData("Un service Rails", "ruby-on-rails")]
    [InlineData("Une application ASP.NET", "asp-net-core")]
    public void Analyze_RecognizesCommonFrameworkAliases(string description, string expectedFrameworkId)
    {
        var catalog = FrameworkCatalog.LoadEmbedded();
        var analysis = ProjectDescriptionAnalyzer.Analyze(description, catalog);

        Assert.Contains(
            expectedFrameworkId,
            analysis.Recommendations.Select(recommendation => recommendation.FrameworkId));
    }

    [Fact]
    public void Analyze_RecognizesLanguagesDeclaredInTheCatalog()
    {
        var catalog = FrameworkCatalog.LoadEmbedded();

        var analysis = ProjectDescriptionAnalyzer.Analyze(
            "Créer un service C# et Python avec TypeScript côté client.",
            catalog);

        Assert.Equal(["C#", "Python", "TypeScript"], analysis.Languages);
    }

    [Fact]
    public void Analyze_RecognizesAliasesForPunctuatedLanguageNames()
    {
        var catalog = FrameworkCatalog.LoadEmbedded();
        var analysis = ProjectDescriptionAnalyzer.Analyze("Créer un service en C sharp et cpp.", catalog);

        Assert.Equal(["C#", "C++"], analysis.Languages);
    }

    [Fact]
    public void Analyze_UsesDetectedLanguageForFrameworkFallbacks()
    {
        var catalog = FrameworkCatalog.LoadEmbedded();
        var analysis = ProjectDescriptionAnalyzer.Analyze("Une API en Python", catalog);

        Assert.Equal("fastapi", Assert.Single(analysis.Recommendations).FrameworkId);
    }

    [Fact]
    public void Analyze_DoesNotRecommendWebReactForReactNative()
    {
        var catalog = FrameworkCatalog.LoadEmbedded();
        var analysis = ProjectDescriptionAnalyzer.Analyze(
            "Une application web React Native avec une API en Python",
            catalog);

        Assert.Contains("react-native", analysis.Recommendations.Select(item => item.FrameworkId));
        Assert.Contains("fastapi", analysis.Recommendations.Select(item => item.FrameworkId));
        Assert.DoesNotContain("react", analysis.Recommendations.Select(item => item.FrameworkId));
        Assert.Contains(ProjectType.Mobile, analysis.ProjectTypes);
    }

    [Fact]
    public void Analyze_UsesLanguageCompatibleWebFrameworkAlongsideMentionedApiFramework()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze(
            "Je veux une application web en C# avec une API en ASP.NET.");

        Assert.Equal(["blazor", "asp-net-core"], analysis.Recommendations.Select(item => item.FrameworkId));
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
    public void Analyze_RecognizesEveryModuleNameFromTheCatalog()
    {
        var frameworks = FrameworkCatalog.LoadEmbedded();
        var modules = ModuleCatalog.LoadEmbedded();

        foreach (var module in modules.Modules)
        {
            var analysis = ProjectDescriptionAnalyzer.Analyze(module.Name, frameworks, modules);

            Assert.Contains(
                analysis.ModuleIntents,
                item => item.Id == module.Id && item.Intent == ResourceIntent.Requested);
        }
    }

    [Fact]
    public void Analyze_DetectsModuleAndServiceNegationsIndependently()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze(
            "Ajouter PostgreSQL, pas de Redis, sans module Tests, avec Docker et ne pas utiliser SQLite.");

        Assert.Contains(
            analysis.ModuleIntents,
            item => item.Id == "db" && item.Intent == ResourceIntent.Requested);
        Assert.Contains(
            analysis.ModuleIntents,
            item => item.Id == "redis" && item.Intent == ResourceIntent.Excluded);
        Assert.Contains(
            analysis.ModuleIntents,
            item => item.Id == "tests" && item.Intent == ResourceIntent.Excluded);
        Assert.Contains(
            analysis.ModuleIntents,
            item => item.Id == "docker" && item.Intent == ResourceIntent.Requested);
        Assert.Contains(
            analysis.ModuleIntents,
            item => item.Id == "sqlite" && item.Intent == ResourceIntent.Excluded);
        Assert.Contains(
            analysis.ServiceIntents,
            item => item.Id == "postgresql" && item.Intent == ResourceIntent.Requested);
        Assert.Contains(
            analysis.ServiceIntents,
            item => item.Id == "redis" && item.Intent == ResourceIntent.Excluded);
        Assert.Contains(
            analysis.ServiceIntents,
            item => item.Id == "sqlite" && item.Intent == ResourceIntent.Excluded);
        Assert.Equal(DockerIntent.Requested, analysis.DockerIntent);
    }

    [Fact]
    public void Analyze_ProvidesJustifiedRecommendationsAlternativesAndPrerequisites()
    {
        var catalog = FrameworkCatalog.LoadEmbedded();
        var analysis = ProjectDescriptionAnalyzer.Analyze("Un site web accessible.", catalog);
        var recommendation = Assert.Single(analysis.Recommendations);
        var framework = catalog.FindById(recommendation.FrameworkId);
        Assert.NotNull(framework);

        Assert.False(string.IsNullOrWhiteSpace(recommendation.Reason));
        Assert.NotEmpty(recommendation.Alternatives);
        Assert.Equal(framework.Prerequisites, recommendation.Prerequisites);
        Assert.Contains("site web", analysis.RecognizedTerms);
        Assert.DoesNotContain("React", analysis.RecognizedTerms);
    }

    [Fact]
    public void Analyze_FormatsRecognizedFrenchKeywordsWithAccents()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze("Un tableau de données.");

        Assert.Contains("données", analysis.RecognizedTerms);
    }

    [Fact]
    public void Analyze_DoesNotMatchFrameworkNamesInsideLargerWords()
    {
        var analysis = ProjectDescriptionAnalyzer.Analyze("Une interface réactive pour le suivi des tâches.");

        Assert.Empty(analysis.Recommendations);
        Assert.Equal(DockerIntent.NotMentioned, analysis.DockerIntent);
    }
}
