using System.Collections.Concurrent;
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
    IReadOnlyList<ProjectType> ProjectTypes,
    IReadOnlyList<string> Languages);

public static partial class ProjectDescriptionAnalyzer
{
    private static readonly Lazy<FrameworkCatalog> EmbeddedCatalog = new(FrameworkCatalog.LoadEmbedded);
    private static readonly ConcurrentDictionary<string, Regex> TermRegexes = new(StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, string[]> FrameworkAliasMap =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["asp-net-core"] = ["aspnet", "asp.net", ".net"],
            ["nextjs"] = ["next js"],
            ["solidjs"] = ["solid js"],
            ["sveltekit"] = ["svelte kit"],
            ["remix"] = ["react router"],
            ["ruby-on-rails"] = ["rails"],
            ["nestjs"] = ["nest js", "nest.js"],
            ["actix-web"] = ["actix web"],
            ["spring-boot"] = ["spring boot"],
            ["dotnet-maui"] = [".net maui", "dotnet maui"],
            ["jetpack-compose"] = ["jetpack compose"],
            ["react-native"] = ["react native"],
            ["compose-multiplatform"] = ["compose multiplatform"]
        };
    private static readonly IReadOnlyDictionary<string, string[]> LanguageAliasMap =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["c#"] = ["c sharp", "csharp"],
            ["c++"] = ["cpp", "c plus plus"],
            ["javascript"] = ["js"],
            ["typescript"] = ["ts"],
            ["go"] = ["golang"]
        };

    public static ProjectDescriptionAnalysis Analyze(string description)
        => Analyze(description, EmbeddedCatalog.Value);

    public static ProjectDescriptionAnalysis Analyze(string description, FrameworkCatalog catalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(catalog);

        var normalizedDescription = Normalize(description);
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

        var frameworkMentions = FindFrameworkMentions(normalizedDescription, catalog);
        var languages = FindLanguages(normalizedDescription, catalog);
        foreach (var mention in frameworkMentions)
        {
            var inferredType = ProjectTypeForCategory(mention.Framework.Category);
            if (inferredType is not null && !projectTypes.Contains(inferredType.Value))
            {
                projectTypes.Add(inferredType.Value);
            }
        }

        if (ContainsAny(normalizedDescription, "full stack", "full-stack", "fullstack")
            || projectTypes.Contains(ProjectType.Api) && projectTypes.Contains(ProjectType.Website))
        {
            projectTypes.Add(ProjectType.FullStack);
        }

        var recommendations = new List<FrameworkRecommendation>();

        if (projectTypes.Contains(ProjectType.Desktop)
            && !HasMentionedCategory(frameworkMentions, "Bureau"))
        {
            AddFallbackRecommendation(
                recommendations,
                catalog,
                ["Bureau"],
                languages,
                "avalonia",
                "La description indique une application de bureau.");
        }

        if (projectTypes.Contains(ProjectType.Website)
            && !HasMentionedCategory(frameworkMentions, "Interface web", "Application web", "Site web")
            && !HasMentionedRelatedFramework(frameworkMentions, catalog, "react", "Mobile"))
        {
            AddFallbackRecommendation(
                recommendations,
                catalog,
                ["Interface web", "Application web", "Site web"],
                languages,
                "react",
                "La description indique une interface web.");
        }

        if (projectTypes.Contains(ProjectType.Api)
            && !HasMentionedCategory(frameworkMentions, "Web API"))
        {
            AddFallbackRecommendation(
                recommendations,
                catalog,
                ["Web API"],
                languages,
                "asp-net-core",
                "La description indique une API ou un service web.");
        }

        recommendations.AddRange(frameworkMentions.Select(mention =>
            new FrameworkRecommendation(
                mention.Framework.Id,
                $"Le framework « {mention.Framework.Name} » est mentionné dans la description.")));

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

        return new ProjectDescriptionAnalysis(recommendations, dockerIntent, projectTypes, languages);
    }

    public static string FormatProjectType(ProjectType projectType) =>
        projectType switch
        {
            ProjectType.Game => "jeu",
            ProjectType.Mobile => "application mobile",
            ProjectType.Desktop => "application de bureau",
            ProjectType.CommandLine => "outil en ligne de commande",
            ProjectType.Data => "application de données",
            ProjectType.DevOps => "infrastructure/DevOps",
            ProjectType.Api => "API",
            ProjectType.Website => "site ou interface web",
            ProjectType.FullStack => "application full-stack",
            _ => throw new ArgumentOutOfRangeException(nameof(projectType), projectType, null)
        };

    private static IReadOnlyList<FrameworkMention> FindFrameworkMentions(
        string normalizedDescription,
        FrameworkCatalog catalog)
    {
        var candidates = new List<FrameworkMention>();
        foreach (var framework in catalog.Frameworks)
        {
            foreach (var alias in GetFrameworkAliases(framework))
            {
                foreach (Match match in TermRegex(alias).Matches(normalizedDescription))
                {
                    candidates.Add(new FrameworkMention(framework, match.Index, match.Length));
                }
            }
        }

        var selected = new List<FrameworkMention>();
        foreach (var candidate in candidates
            .OrderByDescending(mention => mention.Length)
            .ThenBy(mention => mention.Index))
        {
            if (selected.Any(mention =>
                    string.Equals(mention.Framework.Id, candidate.Framework.Id, StringComparison.Ordinal)
                    || Overlaps(mention, candidate)))
            {
                continue;
            }

            selected.Add(candidate);
        }

        return selected.OrderBy(mention => mention.Index).ToArray();
    }

    private static IReadOnlyList<string> FindLanguages(
        string normalizedDescription,
        FrameworkCatalog catalog)
    {
        var candidates = new List<LanguageMention>();
        var languages = catalog.Frameworks
            .SelectMany(framework => framework.Language.Split(',', StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var language in languages)
        {
            foreach (var alias in GetLanguageAliases(language))
            {
                foreach (Match match in TermRegex(alias).Matches(normalizedDescription))
                {
                    candidates.Add(new LanguageMention(language, match.Index, match.Length));
                }
            }
        }

        return candidates
            .OrderByDescending(mention => mention.Length)
            .ThenBy(mention => mention.Index)
            .DistinctBy(mention => mention.Language, StringComparer.OrdinalIgnoreCase)
            .OrderBy(mention => mention.Index)
            .Select(mention => mention.Language)
            .ToArray();
    }

    private static IEnumerable<string> GetFrameworkAliases(FrameworkDefinition framework)
    {
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        var primaryName = framework.Name.Split(" (", StringSplitOptions.None)[0].Trim();
        AddAlias(aliases, framework.Id.Replace('-', ' '));
        AddAlias(aliases, framework.Id.Replace("-", "", StringComparison.Ordinal));
        AddAlias(aliases, primaryName);
        AddAlias(aliases, Regex.Replace(primaryName, "([a-z0-9])([A-Z])", "$1 $2", RegexOptions.CultureInvariant));
        AddAlias(aliases, Regex.Replace(primaryName, @"[^\p{L}\p{N}]+", " ", RegexOptions.CultureInvariant));
        AddAlias(aliases, Regex.Replace(primaryName, @"[^\p{L}\p{N}]", "", RegexOptions.CultureInvariant));

        if (FrameworkAliasMap.TryGetValue(framework.Id, out var additionalAliases))
        {
            foreach (var alias in additionalAliases)
            {
                AddAlias(aliases, alias);
            }
        }

        return aliases;
    }

    private static IEnumerable<string> GetLanguageAliases(string language)
    {
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        AddAlias(aliases, language);
        if (LanguageAliasMap.TryGetValue(language.ToLowerInvariant(), out var additionalAliases))
        {
            foreach (var alias in additionalAliases)
            {
                AddAlias(aliases, alias);
            }
        }

        return aliases;
    }

    private static void AddAlias(ISet<string> aliases, string value)
    {
        var normalized = Normalize(value).Trim();
        if (normalized.Length > 1)
        {
            aliases.Add(normalized);
        }
    }

    private static bool HasMentionedCategory(
        IReadOnlyList<FrameworkMention> mentions,
        params string[] categories) =>
        mentions.Any(mention => categories.Contains(mention.Framework.Category, StringComparer.OrdinalIgnoreCase));

    private static void AddFallbackRecommendation(
        ICollection<FrameworkRecommendation> recommendations,
        FrameworkCatalog catalog,
        IReadOnlyList<string> categories,
        IReadOnlyList<string> languages,
        string frameworkId,
        string reason)
    {
        var framework = catalog.Frameworks.FirstOrDefault(candidate =>
            categories.Contains(candidate.Category, StringComparer.OrdinalIgnoreCase)
            && languages.Any(language =>
                candidate.Language.Split(',', StringSplitOptions.TrimEntries)
                    .Contains(language, StringComparer.OrdinalIgnoreCase)));
        if (framework is null && languages.Count == 0)
        {
            framework = catalog.FindById(frameworkId);
        }

        if (framework is not null)
        {
            recommendations.Add(new FrameworkRecommendation(
                framework.Id,
                languages.Count == 0
                    ? reason
                    : $"Le type de projet et le langage indiqué correspondent à « {framework.Name} »."));
        }
    }

    private static bool HasMentionedRelatedFramework(
        IReadOnlyList<FrameworkMention> mentions,
        FrameworkCatalog catalog,
        string targetFrameworkId,
        params string[] sourceCategories)
    {
        foreach (var mention in mentions)
        {
            if (!sourceCategories.Contains(mention.Framework.Category, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var pendingIds = new Stack<string>(mention.Framework.AssociatedFrameworkIds);
            var visitedIds = new HashSet<string>(StringComparer.Ordinal);
            while (pendingIds.TryPop(out var frameworkId))
            {
                if (!visitedIds.Add(frameworkId))
                {
                    continue;
                }

                if (string.Equals(frameworkId, targetFrameworkId, StringComparison.Ordinal))
                {
                    return true;
                }

                var associatedFramework = catalog.FindById(frameworkId);
                if (associatedFramework is not null)
                {
                    foreach (var associatedId in associatedFramework.AssociatedFrameworkIds)
                    {
                        pendingIds.Push(associatedId);
                    }
                }
            }
        }

        return false;
    }

    private static bool Overlaps(FrameworkMention left, FrameworkMention right) =>
        left.Index < right.Index + right.Length && right.Index < left.Index + left.Length;

    private static void AddProjectType(
        ICollection<ProjectType> projectTypes,
        ProjectType projectType,
        string normalizedDescription,
        params string[] phrases)
    {
        if (!projectTypes.Contains(projectType) && ContainsAny(normalizedDescription, phrases))
        {
            projectTypes.Add(projectType);
        }
    }

    private static ProjectType? ProjectTypeForCategory(string category) =>
        category.ToLowerInvariant() switch
        {
            "jeu" => ProjectType.Game,
            "mobile" => ProjectType.Mobile,
            "bureau" => ProjectType.Desktop,
            "cli" => ProjectType.CommandLine,
            "données" => ProjectType.Data,
            "ia" => ProjectType.Data,
            "infrastructure" => ProjectType.DevOps,
            "web api" => ProjectType.Api,
            "application web" => ProjectType.Website,
            "interface web" => ProjectType.Website,
            "site web" => ProjectType.Website,
            _ => null
        };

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
        TermRegexes.GetOrAdd(
            term,
            static value => new Regex(
                $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(value)}(?![\p{{L}}\p{{N}}])",
                RegexOptions.CultureInvariant));

    private sealed record FrameworkMention(FrameworkDefinition Framework, int Index, int Length);

    private sealed record LanguageMention(string Language, int Index, int Length);
}
