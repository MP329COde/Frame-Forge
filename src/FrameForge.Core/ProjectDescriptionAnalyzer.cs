using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FrameForge.Core;

public enum DockerIntent
{
    NotMentioned,
    Requested,
    Excluded
}

public enum ProjectType
{
    Game,
    Mobile,
    Desktop,
    CommandLine,
    Data,
    DevOps,
    Api,
    Website,
    FullStack
}

public sealed record FrameworkRecommendation(string FrameworkId, string Reason);

public sealed record ProjectDescriptionAnalysis(
    IReadOnlyList<FrameworkRecommendation> Recommendations,
    DockerIntent DockerIntent,
    IReadOnlyList<ProjectType> ProjectTypes);

public static partial class ProjectDescriptionAnalyzer
{
    public static ProjectDescriptionAnalysis Analyze(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        var normalizedDescription = Normalize(description);
        var recommendations = new List<FrameworkRecommendation>();
        var projectTypes = new List<ProjectType>();

        AddProjectType(
            projectTypes,
            ProjectType.Game,
            normalizedDescription,
            "jeu",
            "jeux",
            "game",
            "gaming");
        AddProjectType(
            projectTypes,
            ProjectType.Mobile,
            normalizedDescription,
            "mobile",
            "android",
            "ios",
            "iphone");
        AddProjectType(
            projectTypes,
            ProjectType.Desktop,
            normalizedDescription,
            "application de bureau",
            "application desktop",
            "desktop");
        AddProjectType(
            projectTypes,
            ProjectType.CommandLine,
            normalizedDescription,
            "cli",
            "ligne de commande",
            "command line",
            "outil terminal");
        AddProjectType(
            projectTypes,
            ProjectType.Data,
            normalizedDescription,
            "donnees",
            "data",
            "analytique",
            "machine learning",
            "apprentissage automatique",
            "intelligence artificielle",
            "ia");
        AddProjectType(
            projectTypes,
            ProjectType.DevOps,
            normalizedDescription,
            "devops",
            "infrastructure",
            "ci/cd",
            "deploiement",
            "pipeline",
            "kubernetes",
            "terraform",
            "ansible");
        AddProjectType(
            projectTypes,
            ProjectType.Api,
            normalizedDescription,
            "api",
            "backend",
            "back-end",
            "serveur web",
            "service http");
        AddProjectType(
            projectTypes,
            ProjectType.Website,
            normalizedDescription,
            "site web",
            "website",
            "application web",
            "interface web",
            "frontend",
            "front-end");

        if (ContainsAny(normalizedDescription, "full stack", "full-stack", "fullstack")
            || projectTypes.Contains(ProjectType.Api) && projectTypes.Contains(ProjectType.Website))
        {
            projectTypes.Add(ProjectType.FullStack);
        }

        if (ContainsAny(normalizedDescription, "avalonia", "application de bureau", "application desktop", "desktop"))
        {
            recommendations.Add(new FrameworkRecommendation(
                "avalonia",
                "La description indique une application de bureau."));
        }

        if (ContainsAny(normalizedDescription, "react", "interface web", "frontend", "front-end", "site web", "application web"))
        {
            recommendations.Add(new FrameworkRecommendation(
                "react",
                "La description indique une interface web."));
        }

        if (ContainsAny(normalizedDescription, "asp.net", "aspnet", ".net", "api", "backend", "back-end", "serveur web"))
        {
            recommendations.Add(new FrameworkRecommendation(
                "asp-net-core",
                "La description indique une API ou un service .NET."));
        }

        var mentionsDocker = ContainsTerm(normalizedDescription, "docker");
        var excludesDocker = mentionsDocker
            && ContainsAny(
                normalizedDescription,
                "sans docker",
                "sans utiliser docker",
                "pas de docker",
                "aucun docker",
                "without docker",
                "no docker");

        var dockerIntent = !mentionsDocker
            ? DockerIntent.NotMentioned
            : excludesDocker
                ? DockerIntent.Excluded
                : DockerIntent.Requested;

        return new ProjectDescriptionAnalysis(recommendations, dockerIntent, projectTypes);
    }

    private static void AddProjectType(
        ICollection<ProjectType> projectTypes,
        ProjectType projectType,
        string normalizedDescription,
        params string[] phrases)
    {
        if (ContainsAny(normalizedDescription, phrases))
        {
            projectTypes.Add(projectType);
        }
    }

    private static bool ContainsAny(string text, params string[] phrases) =>
        phrases.Any(phrase => ContainsTerm(text, phrase));

    private static bool ContainsTerm(string text, string term) =>
        TermRegex(term).IsMatch(text);

    private static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static Regex TermRegex(string term) =>
        new(
            $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(term)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.CultureInvariant);
}
