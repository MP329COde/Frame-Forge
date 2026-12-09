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

public enum ResourceIntent
{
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

public sealed record FrameworkRecommendation(string FrameworkId, string Reason)
{
    public IReadOnlyList<string> Alternatives { get; init; } = [];

    public IReadOnlyList<string> Prerequisites { get; init; } = [];
}

public sealed record DetectedResource(string Id, string Name, ResourceIntent Intent);

public sealed record ProjectDescriptionAnalysis(
    IReadOnlyList<FrameworkRecommendation> Recommendations,
    DockerIntent DockerIntent,
    IReadOnlyList<ProjectType> ProjectTypes,
    IReadOnlyList<string> Languages,
    IReadOnlyList<DetectedResource> ModuleIntents,
    IReadOnlyList<DetectedResource> ServiceIntents,
    IReadOnlyList<string> RecognizedTerms);

public static partial class ProjectDescriptionAnalyzer
{
    private static readonly Lazy<FrameworkCatalog> EmbeddedCatalog = new(FrameworkCatalog.LoadEmbedded);
    private static readonly Lazy<ModuleCatalog> EmbeddedModuleCatalog = new(ModuleCatalog.LoadEmbedded);
    private static readonly ConcurrentDictionary<string, Regex> TermRegexes = new(StringComparer.Ordinal);
    private static readonly Regex NegatedPrefixRegex = new(
        @"(?:\b(?:sans(?:\s+utiliser)?|pas\s+(?:de|besoin\s+de)|aucun(?:e)?|ne\s+(?:(?:veux|souhaite)\s+pas|pas(?:\s+utiliser)?)|n['’](?:utilise|utilisons)\s+pas|no|without)\s+(?:[\p{L}\p{N}'’-]+\s+){0,2})$",
        RegexOptions.CultureInvariant);
    private static readonly Regex NegatedSuffixRegex = new(
        @"^\s*(?:n['’]est\s+pas|n['’]en\s+(?:veux|ai)\s+pas|is\s+not|not\s+(?:needed|required)|excluded)\b",
        RegexOptions.CultureInvariant);
    private static readonly IReadOnlyDictionary<string, string[]> ModuleAliasMap =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["console-logging"] = ["journaux console", "logs console"],
            ["db"] = ["postgres", "postgresql", "base de donnees", "database"],
            ["documentation"] = ["docs"],
            ["github-actions"] = ["actions github", "workflow github"],
            ["gitlab-ci"] = ["ci gitlab"],
            ["observability"] = ["observabilite", "journaux applicatifs"],
            ["quality"] = ["qualite du code", "formatage"],
            ["tests"] = ["test", "testing"]
        };
    private static readonly ResourceDefinition[] KnownServices =
    [
        new("postgresql", "PostgreSQL", ["postgres", "postgres sql"]),
        new("redis", "Redis", []),
        new("sqlite", "SQLite", [])
    ];
    private static readonly IReadOnlyDictionary<ProjectType, string[]> ProjectTypeKeywords =
        new Dictionary<ProjectType, string[]>
        {
            [ProjectType.Game] = ["jeu", "jeux", "game", "gaming"],
            [ProjectType.Mobile] = ["mobile", "android", "ios", "iphone"],
            [ProjectType.Desktop] = ["application de bureau", "application desktop", "desktop"],
            [ProjectType.CommandLine] = ["cli", "ligne de commande", "command line", "outil terminal"],
            [ProjectType.Data] =
            [
                "donnees",
                "data",
                "analytique",
                "machine learning",
                "apprentissage automatique",
                "intelligence artificielle",
                "ia"
            ],
            [ProjectType.DevOps] =
            [
                "devops",
                "infrastructure",
                "ci/cd",
                "deploiement",
                "pipeline",
                "kubernetes",
                "terraform",
                "ansible"
            ],
            [ProjectType.Api] = ["api", "backend", "back-end", "serveur web", "service http"],
            [ProjectType.Website] =
            [
                "site web",
                "website",
                "application web",
                "interface web",
                "frontend",
                "front-end"
            ],
            [ProjectType.FullStack] = ["full stack", "full-stack", "fullstack"]
        };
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
        => Analyze(description, catalog, EmbeddedModuleCatalog.Value);

    public static ProjectDescriptionAnalysis Analyze(
        string description,
        FrameworkCatalog catalog,
        ModuleCatalog moduleCatalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(moduleCatalog);

        var normalizedDescription = Normalize(description);
        var projectTypes = new List<ProjectType>();

        foreach (var (projectType, phrases) in ProjectTypeKeywords)
        {
            AddProjectType(projectTypes, projectType, normalizedDescription, phrases);
        }

        var frameworkMentions = FindFrameworkMentions(normalizedDescription, catalog);
        var languages = FindLanguages(normalizedDescription, catalog);
        var moduleIntents = FindModuleIntents(normalizedDescription, moduleCatalog);
        var serviceIntents = FindResourceIntents(normalizedDescription, KnownServices);
        foreach (var mention in frameworkMentions)
        {
            var inferredType = ProjectTypeForCategory(mention.Framework.Category);
            if (inferredType is not null && !projectTypes.Contains(inferredType.Value))
            {
                projectTypes.Add(inferredType.Value);
            }
        }

        if ((projectTypes.Contains(ProjectType.Api) && projectTypes.Contains(ProjectType.Website))
            && !projectTypes.Contains(ProjectType.FullStack))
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

        var detailedRecommendations = recommendations.Select(recommendation =>
        {
            var framework = catalog.FindById(recommendation.FrameworkId);
            if (framework is null)
            {
                return recommendation;
            }

            var includedIds = recommendations
                .Select(item => item.FrameworkId)
                .ToHashSet(StringComparer.Ordinal);
            var alternatives = catalog.Frameworks
                .Where(candidate =>
                    string.Equals(candidate.Category, framework.Category, StringComparison.OrdinalIgnoreCase)
                    && !includedIds.Contains(candidate.Id)
                    && (languages.Count == 0
                        || candidate.Language.Split(',', StringSplitOptions.TrimEntries)
                            .Any(language => languages.Contains(language, StringComparer.OrdinalIgnoreCase))))
                .Take(3)
                .Select(candidate => candidate.Name)
                .ToArray();

            return recommendation with
            {
                Alternatives = alternatives,
                Prerequisites = framework.Prerequisites
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray()
            };
        }).ToArray();
        var recognizedTerms = projectTypes
            .SelectMany(projectType => ProjectTypeKeywords[projectType]
                .Where(phrase => ContainsTerm(normalizedDescription, phrase)))
            .Select(FormatRecognizedTerm)
            .Concat(frameworkMentions.Select(mention => mention.Framework.Name))
            .Concat(languages)
            .Concat(moduleIntents.Select(module => module.Name))
            .Concat(serviceIntents.Select(service => service.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var dockerIntent = moduleIntents.FirstOrDefault(module =>
            string.Equals(module.Id, "docker", StringComparison.Ordinal))?.Intent switch
        {
            ResourceIntent.Requested => DockerIntent.Requested,
            ResourceIntent.Excluded => DockerIntent.Excluded,
            _ => DockerIntent.NotMentioned
        };

        return new ProjectDescriptionAnalysis(
            detailedRecommendations,
            dockerIntent,
            projectTypes,
            languages,
            moduleIntents,
            serviceIntents,
            recognizedTerms);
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

    private static string FormatRecognizedTerm(string term) =>
        term switch
        {
            "deploiement" => "déploiement",
            "donnees" => "données",
            _ => term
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

    private static IReadOnlyList<DetectedResource> FindModuleIntents(
        string normalizedDescription,
        ModuleCatalog moduleCatalog)
    {
        var resources = moduleCatalog.Modules.Select(module =>
        {
            var aliases = ModuleAliasMap.TryGetValue(module.Id, out var additionalAliases)
                ? additionalAliases
                : [];
            return new ResourceDefinition(module.Id, module.Name, aliases);
        });

        return FindResourceIntents(normalizedDescription, resources);
    }

    private static IReadOnlyList<DetectedResource> FindResourceIntents(
        string normalizedDescription,
        IEnumerable<ResourceDefinition> resources)
    {
        var detectedResources = new List<(DetectedResource Resource, int Index)>();
        foreach (var resource in resources)
        {
            var matches = GetResourceAliases(resource)
                .SelectMany(alias => TermRegex(alias).Matches(normalizedDescription)
                    .Select(match => new ResourceMatch(match.Index, match.Length)))
                .OrderBy(match => match.Index)
                .ThenByDescending(match => match.Length)
                .ToArray();
            if (matches.Length == 0)
            {
                continue;
            }

            var lastMatch = matches[^1];
            var intent = IsNegated(normalizedDescription, lastMatch)
                ? ResourceIntent.Excluded
                : ResourceIntent.Requested;
            detectedResources.Add((
                new DetectedResource(resource.Id, resource.Name, intent),
                lastMatch.Index));
        }

        return detectedResources
            .OrderBy(item => item.Index)
            .Select(item => item.Resource)
            .ToArray();
    }

    private static IEnumerable<string> GetResourceAliases(ResourceDefinition resource)
    {
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        AddAlias(aliases, resource.Id.Replace('-', ' '));
        AddAlias(aliases, resource.Name);
        foreach (var alias in resource.Aliases)
        {
            AddAlias(aliases, alias);
        }

        return aliases;
    }

    private static bool IsNegated(string normalizedDescription, ResourceMatch match)
    {
        var prefix = normalizedDescription[..match.Index];
        var suffix = normalizedDescription[(match.Index + match.Length)..];
        return NegatedPrefixRegex.IsMatch(prefix) || NegatedSuffixRegex.IsMatch(suffix);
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

    private sealed record ResourceDefinition(string Id, string Name, IReadOnlyList<string> Aliases);

    private sealed record ResourceMatch(int Index, int Length);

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
