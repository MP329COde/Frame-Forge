using System.Net;
using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Site;

public static class StaticSiteGenerator
{
    private const string RepositoryUrl = "https://github.com/MP329COde/Frame-Forge";
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void Generate(FrameworkCatalog catalog, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var fullOutputDirectory = Path.GetFullPath(outputDirectory);
        var parentDirectory = Path.GetDirectoryName(fullOutputDirectory);
        if (parentDirectory is null || !Directory.Exists(parentDirectory))
        {
            throw new DirectoryNotFoundException("Le dossier parent de destination doit exister.");
        }

        if (Directory.Exists(fullOutputDirectory) || File.Exists(fullOutputDirectory))
        {
            throw new IOException($"La destination existe déjà ; aucun fichier ne sera écrasé : {fullOutputDirectory}");
        }

        var styles = DesignTokens.CreateStyles() + Environment.NewLine + SiteStyles;
        var stagingDirectory = Path.Combine(
            parentDirectory,
            $".{Path.GetFileName(fullOutputDirectory)}.frameforge-{Guid.NewGuid():N}.tmp");
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            WriteSite(stagingDirectory, catalog, styles);
            Directory.Move(stagingDirectory, fullOutputDirectory);
        }
        catch (Exception generationException) when (
            generationException is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or JsonException
                or InvalidOperationException)
        {
            if (Directory.Exists(stagingDirectory))
            {
                try
                {
                    Directory.Delete(stagingDirectory, recursive: true);
                }
                catch (Exception cleanupException) when (
                    cleanupException is IOException
                        or UnauthorizedAccessException)
                {
                    throw new IOException(
                        $"La génération du site a échoué et le dossier temporaire n'a pas pu être supprimé : {stagingDirectory}",
                        new AggregateException(generationException, cleanupException));
                }
            }

            throw;
        }
    }

    private static void WriteSite(string root, FrameworkCatalog catalog, string styles)
    {
        Directory.CreateDirectory(Path.Combine(root, "assets"));
        WriteFile(root, "assets/site.css", styles);
        WriteFile(root, "assets/site.js", SiteScript);
        WriteFile(root, "assets/composer.js", ComposerScript);
        WriteEmbeddedAsset(root, "FrameForge.Site.FrameForgeLogoDark.svg", "assets/frameforge-logo-dark.svg");
        WriteEmbeddedAsset(root, "FrameForge.Site.FrameForgeLogoLight.svg", "assets/frameforge-logo-light.svg");
        WriteEmbeddedAsset(root, "FrameForge.Site.FrameForgeMark.svg", "assets/frameforge-mark.svg");
        WritePage(root, "index.html", "Des projets de développement, en toute maîtrise", HomePage(catalog), 0);
        WritePage(root, "catalogue/index.html", "Catalogue", CatalogPage(catalog), 1);
        WritePage(root, "composer/index.html", "Composer un projet", ComposerPage(catalog), 1, "composer.js");
        WritePage(root, "documentation/index.html", "Documentation", DocumentationPage, 1);
        WritePage(root, "downloads/index.html", "Téléchargements", DownloadsPage, 1);
        WritePage(root, "confidentialite/index.html", "Confidentialité", PrivacyPage, 1);

        foreach (var framework in catalog.Frameworks.OrderBy(item => item.Name, StringComparer.CurrentCulture))
        {
            WritePage(
                root,
                Path.Combine("frameworks", framework.Id, "index.html"),
                framework.Name,
                FrameworkPage(framework),
                2);
        }
    }

    private static void WritePage(
        string root,
        string relativePath,
        string title,
        string content,
        int depth,
        string? pageScript = null)
    {
        var prefix = depth == 0 ? "." : string.Join('/', Enumerable.Repeat("..", depth));
        var script = pageScript is null
            ? string.Empty
            : $"<script src=\"{prefix}/assets/{Encode(pageScript)}\" defer></script>";
        var html = $"""
            <!doctype html>
            <html lang="fr">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <meta name="description" content="FrameForge, une boîte à outils locale pour créer et gérer des projets de développement.">
              <meta http-equiv="Content-Security-Policy" content="default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'self'">
              <title>{Encode(title)} — FrameForge</title>
              <link rel="stylesheet" href="{prefix}/assets/site.css">
              <link rel="icon" href="{prefix}/assets/frameforge-mark.svg" type="image/svg+xml">
              <script src="{prefix}/assets/site.js" defer></script>
              {script}
            </head>
            <body>
              <header class="site-header">
                <a class="brand" href="{prefix}/" aria-label="FrameForge — Accueil">
                  <img class="brand-logo brand-logo-dark" src="{prefix}/assets/frameforge-logo-dark.svg" alt="FrameForge">
                  <img class="brand-logo brand-logo-light" src="{prefix}/assets/frameforge-logo-light.svg" alt="FrameForge">
                </a>
                <nav aria-label="Navigation principale">
                  <a href="{prefix}/catalogue/">Catalogue</a>
                  <a href="{prefix}/composer/">Composer</a>
                  <a href="{prefix}/documentation/">Documentation</a>
                </nav>
                <button type="button" class="button theme-toggle" data-theme-toggle aria-label="Basculer entre le thème clair et sombre">Thème clair / sombre</button>
              </header>
              <main>
            {content}
              </main>
              <footer>
                <span>FrameForge — local d'abord, sans télémétrie.</span>
                <nav aria-label="Informations">
                  <a href="{Encode(RepositoryUrl)}">Dépôt GitHub</a>
                  <a href="{prefix}/downloads/">Téléchargements</a>
                  <a href="{prefix}/confidentialite/">Confidentialité</a>
                </nav>
              </footer>
            </body>
            </html>
            """;

        WriteFile(root, relativePath, html);
    }

    private static string HomePage(FrameworkCatalog catalog)
    {
        var featured = catalog.Frameworks
            .OrderBy(item => item.Name, StringComparer.CurrentCulture)
            .Take(3)
            .Select(item => FrameworkCard(item, "./"))
            .ToArray();
        return $"""
            <section class="hero">
              <p class="eyebrow">Une boîte à outils locale pour développeurs</p>
              <h1>Choisissez vos outils. Gardez la maîtrise.</h1>
              <p>Explorez des frameworks documentés et préparez un projet avec la CLI FrameForge. Les données restent sur votre appareil.</p>
              <div class="actions">
                <a class="button primary" href="./catalogue/">Explorer le catalogue</a>
                <a class="button" href="./composer/">Composer une commande</a>
              </div>
              <p class="support-note">{catalog.Frameworks.Count} frameworks documentés dans le catalogue local.</p>
            </section>
            <section aria-labelledby="featured-title">
              <div class="section-heading">
                <div><p class="eyebrow">Catalogue local</p><h2 id="featured-title">Frameworks disponibles</h2></div>
                <a href="./catalogue/">Tout afficher</a>
              </div>
              <div class="cards">{string.Join(Environment.NewLine, featured)}</div>
            </section>
            <section class="notice">
              <h2>Pas de génération dans le navigateur</h2>
              <p>Le compositeur affiche une commande pour la CLI locale. Vérifiez le plan avant de l'exécuter ; les prérequis et les accès réseau sont indiqués.</p>
            </section>
            """;
    }

    private static string CatalogPage(FrameworkCatalog catalog)
    {
        var categories = catalog.Frameworks
            .Select(item => item.Category)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(item => item, StringComparer.CurrentCulture)
            .ToArray();
        var languages = catalog.Frameworks
            .Select(item => item.Language)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(item => item, StringComparer.CurrentCulture)
            .ToArray();
        var filters = string.Join(
            Environment.NewLine,
            categories.Select(category => $"<option value=\"{Encode(category)}\">{Encode(category)}</option>"));
        var languageFilters = string.Join(
            Environment.NewLine,
            languages.Select(language => $"<option value=\"{Encode(language)}\">{Encode(language)}</option>"));
        var cards = string.Join(
            Environment.NewLine,
            catalog.Frameworks
                .OrderBy(item => item.Name, StringComparer.CurrentCulture)
                .Select(item => FrameworkCard(item, "../")));

        return $"""
            <section class="page-heading">
              <p class="eyebrow">Fiches locales</p>
              <h1>Catalogue de frameworks</h1>
              <p>Le niveau de support indique l'étendue des vérifications effectuées par le projet.</p>
            </section>
            <section class="filters" aria-label="Filtres du catalogue">
              <label>Rechercher <input type="search" data-catalog-search placeholder="Nom, langage ou catégorie"></label>
              <label>Catégorie
                <select data-catalog-category>
                  <option value="">Toutes les catégories</option>
                  {filters}
                </select>
              </label>
              <label>Langage
                <select data-catalog-language>
                  <option value="">Tous les langages</option>
                  {languageFilters}
                </select>
              </label>
              <label>Trier par
                <select data-catalog-sort>
                  <option value="name-asc">Nom (A à Z)</option>
                  <option value="name-desc">Nom (Z à A)</option>
                </select>
              </label>
              <p data-catalog-count aria-live="polite">{catalog.Frameworks.Count} résultats</p>
            </section>
            <div class="cards" data-catalog-list>
              {cards}
            </div>
            <p class="empty-state" data-catalog-empty hidden>Aucun framework ne correspond à ces filtres.</p>
            """;
    }

    private static string FrameworkCard(FrameworkDefinition framework, string pathPrefix)
    {
        var search = $"{framework.Name} {framework.Id} {framework.Language} {framework.Category}";
        var frameworkPath = $"{pathPrefix}frameworks/{framework.Id}/";
        return $"""
            <article class="card framework-card"
                     data-framework-card
                     data-search="{Encode(search)}"
                     data-name="{Encode(framework.Name)}"
                     data-category="{Encode(framework.Category)}"
                     data-language="{Encode(framework.Language)}">
              <div class="card-heading">
                <h2><a href="{Encode(frameworkPath)}">{Encode(framework.Name)}</a></h2>
                <span class="badge">{Encode(FormatSupport(framework.SupportLevel))}</span>
              </div>
              <p class="meta">{Encode(framework.Language)} · {Encode(framework.Category)}</p>
              <p>{Encode(framework.Description)}</p>
              <a class="text-link" href="{Encode(frameworkPath)}">Consulter la fiche</a>
            </article>
            """;
    }

    private static string FrameworkPage(FrameworkDefinition framework)
    {
        var recipe = RecipeCatalog.LoadEmbedded().FindById(framework.Id);
        var prerequisites = framework.Prerequisites
            .Select(prerequisite => $"<li>Prérequis du catalogue : {Encode(prerequisite)} — Non vérifié.</li>")
            .Concat(recipe?.RequiredTools.Select(FormatToolRequirement)
                .Select(requirement => $"<li>Outil requis par la recette : {Encode(requirement)} — Non vérifié.</li>")
                ?? []);
        var prerequisiteList = string.Join(Environment.NewLine, prerequisites);
        if (string.IsNullOrEmpty(prerequisiteList))
        {
            prerequisiteList = "<li>Non vérifié — aucun prérequis déclaratif disponible.</li>";
        }

        var creationAction = framework.SupportLevel != FrameworkSupportLevel.Reference
            && recipe is not null
            && string.Equals(recipe.FrameworkId, framework.Id, StringComparison.OrdinalIgnoreCase)
            && (recipe.Generator is DotnetTemplateGenerator or CreateViteGenerator or DeclarativeFilesGenerator)
                ? """<a class="button" href="../../composer/">Composer une commande FrameForge</a>"""
                : "<p>Commande de création : Non vérifié — aucune recette Core prise en charge.</p>";
        return $"""
            <section class="page-heading">
              <a class="text-link" href="../../catalogue/">← Retour au catalogue</a>
              <p class="eyebrow">{Encode(framework.Language)} · {Encode(framework.Category)}</p>
              <h1>{Encode(framework.Name)}</h1>
              <span class="badge">{Encode(FormatSupport(framework.SupportLevel))}</span>
            </section>
            <section class="content-panel">
              <h2>À propos</h2>
              <p>{Encode(framework.Description)}</p>
              <h2>Cas d’utilisation</h2>
              {RenderFrameworkValues(framework.UseCases)}
              <h2>Points forts</h2>
              {RenderFrameworkValues(framework.Strengths)}
              <h2>Limites</h2>
              {RenderFrameworkValues(framework.Limitations)}
              <h2>Prérequis déclarés</h2>
              <ul>{prerequisiteList}</ul>
              <p class="notice compact">Vérification et compatibilité par système : Non vérifié. Le contrat Core ne déclare pas les prérequis par système.</p>
              <h2>Commande de création</h2>
              {creationAction}
              <a class="button" href="{Encode(framework.DocumentationUrl)}" target="_blank" rel="noopener noreferrer">Documentation officielle ↗</a>
            </section>
            """;
    }

    private static string RenderFrameworkValues(IReadOnlyList<string> values) =>
        values.Count == 0
            ? "<p>Non renseigné dans le catalogue.</p>"
            : $"<ul>{string.Join(Environment.NewLine, values.Select(value => $"<li>{Encode(value)}</li>"))}</ul>";

    private static string ComposerPage(FrameworkCatalog catalog)
    {
        var modules = ModuleCatalog.LoadEmbedded();
        var recipes = RecipeCatalog.LoadEmbedded();
        var frameworkOptions = string.Join(
            Environment.NewLine,
            catalog.Frameworks
                .OrderBy(item => item.Name, StringComparer.CurrentCulture)
                .Select(framework =>
                {
                    var recipe = recipes.FindById(framework.Id);
                    var supportsCliGeneration = framework.SupportLevel != FrameworkSupportLevel.Reference
                        && recipe is not null
                        && string.Equals(recipe.FrameworkId, framework.Id, StringComparison.OrdinalIgnoreCase)
                        && (recipe.Generator is DotnetTemplateGenerator or CreateViteGenerator or DeclarativeFilesGenerator);
                    var requiresNetwork = recipe is not null
                        && (recipe.Generator is CreateViteGenerator
                            || recipe.Steps.OfType<RunExecutableRecipeStep>().Any(step => step.RequiresNetwork)
                            || recipe.Steps.OfType<AddPackageReferenceRecipeStep>()
                                .Any(step => step.Manager == RecipePackageManager.Npm));
                    return $"""
                        <option value="{Encode(framework.Id)}"
                                data-support="{Encode(framework.SupportLevel.ToString())}"
                                data-cli-generation="{supportsCliGeneration.ToString().ToLowerInvariant()}"
                                data-requires-network="{requiresNetwork.ToString().ToLowerInvariant()}">{Encode(framework.Name)} — {Encode(FormatSupport(framework.SupportLevel))}</option>
                        """;
                }));
        var prerequisitePanels = string.Join(
            Environment.NewLine,
            catalog.Frameworks.Select(framework =>
            {
                var recipe = recipes.FindById(framework.Id);
                var declaredPrerequisites = framework.Prerequisites
                    .Select(prerequisite => $"Prérequis du catalogue : {Encode(prerequisite)} — Non vérifié.")
                    .Concat(recipe?.RequiredTools.Select(FormatToolRequirement)
                        .Select(requirement => $"Outil requis par la recette : {Encode(requirement)} — Non vérifié.")
                        ?? []);
                var prerequisiteItems = string.Join(
                    Environment.NewLine,
                    declaredPrerequisites.Select(prerequisite => $"<li>{prerequisite}</li>"));
                if (string.IsNullOrEmpty(prerequisiteItems))
                {
                    prerequisiteItems = "<li>Non vérifié — aucun prérequis déclaratif disponible.</li>";
                }

                return $"""
                    <section data-composer-prerequisites="{Encode(framework.Id)}" hidden>
                      <h2>Prérequis déclarés — {Encode(framework.Name)}</h2>
                      <ul>{prerequisiteItems}</ul>
                      <p class="support-note">Disponibilité et compatibilité par système : Non vérifié. Le contrat Core ne déclare pas de prérequis par système.</p>
                      <ul class="support-note">
                        <li>Windows : Non vérifié.</li>
                        <li>macOS : Non vérifié.</li>
                        <li>Linux : Non vérifié.</li>
                      </ul>
                    </section>
                    """;
            }));
        var moduleGroups = string.Join(
            Environment.NewLine,
            catalog.Frameworks.Select(framework =>
            {
                var recipe = recipes.FindById(framework.Id);
                if (framework.SupportLevel == FrameworkSupportLevel.Reference
                    || recipe is null
                    || !string.Equals(recipe.FrameworkId, framework.Id, StringComparison.OrdinalIgnoreCase))
                {
                    return string.Empty;
                }

                var compatible = modules.Modules
                    .Where(module => module.SupportedFrameworkIds.Contains(framework.Id, StringComparer.OrdinalIgnoreCase))
                    .OrderBy(module => module.Name, StringComparer.CurrentCulture)
                    .ToArray();
                var networkModules = compatible
                    .Where(module => recipe.Generator is CreateViteGenerator
                        && module.Operations.Any(operation => operation.Kind == ModuleOperationKind.AddPackageReference))
                    .Select(module => module.Id);
                var baseline = ModuleDependencyResolver.Resolve(modules.Modules, framework.Id, recipe.Modules);
                var options = compatible.Select(module =>
                {
                    var resolution = ModuleDependencyResolver.Resolve(
                        modules.Modules, framework.Id, recipe.Modules.Append(module.Id));
                    var pairs = compatible
                        .Where(other => other.Id != module.Id)
                        .Select(other => new
                        {
                            id = other.Id,
                            issues = ModuleDependencyResolver.Resolve(
                                modules.Modules, framework.Id, recipe.Modules.Concat([module.Id, other.Id]))
                                .Issues.Select(issue => issue.Message).ToArray()
                        })
                        .Where(pair => pair.issues.Length > 0);
                    return $"""
                        <label class="checkbox">
                          <input type="checkbox" value="{Encode(module.Id)}" data-composer-module
                                 data-resolution="{Encode(JsonSerializer.Serialize(resolution))}"
                                 data-pairs="{Encode(JsonSerializer.Serialize(pairs))}">
                          <span>{Encode(module.Name)} — {Encode(module.Description)}</span>
                        </label>
                        """;
                });
                return $"""
                    <fieldset data-module-group="{Encode(framework.Id)}" data-baseline="{Encode(JsonSerializer.Serialize(baseline))}"
                              data-network-modules="{Encode(JsonSerializer.Serialize(networkModules))}" hidden>
                      <legend>Modules compatibles</legend>
                      {string.Join(Environment.NewLine, options)}
                      {(compatible.Length == 0 ? "<p>Aucun module compatible dans le catalogue.</p>" : string.Empty)}
                    </fieldset>
                    """;
            }));

        return $"""
            <section class="page-heading">
              <p class="eyebrow">Sans IA, sans exécution dans le navigateur</p>
              <h1>Composer une commande</h1>
              <p>Choisissez votre système, un framework et ses modules compatibles. La commande reste affichée ici ; rien n'est lancé ni envoyé à un serveur.</p>
              <p class="notice compact">Prérequis : clonez FrameForge et exécutez la commande depuis la racine du dépôt avec le SDK .NET 10.</p>
            </section>
            <form class="content-panel composer" data-composer>
              <label>Framework
                <select name="framework" data-composer-framework required>
                  {frameworkOptions}
                </select>
              </label>
              <label>Système
                <select name="system" data-composer-system>
                  <option value="macos">macOS (shell POSIX)</option>
                  <option value="linux">Linux (shell POSIX)</option>
                  <option value="windows">Windows (PowerShell)</option>
                </select>
              </label>
              <label>Nom du projet
                <input name="name" data-composer-name pattern="[A-Za-z][A-Za-z0-9._-]&#123;0,63&#125;" required>
              </label>
              <label>Dossier parent
                <input name="directory" data-composer-directory value="." required>
              </label>
              <div data-composer-prerequisites-list>{prerequisitePanels}</div>
              <p class="notice compact" data-composer-os-status aria-live="polite"></p>
              {moduleGroups}
              <p data-composer-modules-message aria-live="polite"></p>
              <label class="checkbox" data-network-option hidden>
                <input type="checkbox" data-composer-network>
                Autoriser explicitement les accès réseau déclarés par la recette.
              </label>
              <p class="notice compact" data-composer-message aria-live="polite">Vérifiez les prérequis affichés avant d'exécuter la commande.</p>
              <div class="command-output">
                <label for="generated-command">Commande CLI générée (exécution par système : Non vérifié)</label>
                <pre><code id="generated-command" data-composer-output></code></pre>
                <button class="button" type="button" data-composer-copy disabled>Copier la commande</button>
              </div>
              <p class="support-note" data-composer-storage aria-live="polite">Vos choix sont conservés uniquement en local dans votre navigateur.</p>
            </form>
            """;
    }

    private static string FormatToolRequirement(RecipeToolRequirement requirement)
    {
        var toolName = requirement.Tool switch
        {
            RecipeTool.Dotnet => "SDK .NET",
            RecipeTool.Npm => "npm",
            RecipeTool.Git => "Git",
            RecipeTool.Node => "Node.js",
            _ => throw new ArgumentOutOfRangeException(nameof(requirement), requirement.Tool, null)
        };
        if (requirement.VersionRanges.Count == 0)
        {
            return $"{toolName} (version non déclarée)";
        }

        var ranges = requirement.VersionRanges.Select(range =>
        {
            var minimum = range.MinimumVersion is null
                ? null
                : $"{(range.IncludeMinimum ? ">=" : ">")} {range.MinimumVersion}";
            var maximum = range.MaximumVersion is null
                ? null
                : $"{(range.IncludeMaximum ? "<=" : "<")} {range.MaximumVersion}";
            var bounds = string.Join(" et ", new[] { minimum, maximum }.Where(bound => bound is not null));
            return string.IsNullOrEmpty(bounds) ? "plage non déclarée" : bounds;
        });
        return $"{toolName} : {string.Join(" ou ", ranges)}";
    }

    private const string DocumentationPage = """
        <section class="page-heading">
          <p class="eyebrow">Aide locale</p>
          <h1>Documentation</h1>
          <p>Les guides de référence sont inclus dans le dépôt FrameForge, pas téléchargés par ce site statique.</p>
        </section>
        <section class="content-panel">
          <h2>Utiliser la CLI</h2>
          <pre><code>dotnet run --project src/FrameForge.Cli -- --help
          dotnet run --project src/FrameForge.Cli -- catalog list
          dotnet run --project src/FrameForge.Cli -- doctor</code></pre>
          <h2>Créer un projet</h2>
          <p>La CLI affiche un plan avant toute génération. Les recettes React demandent l'option <code>--allow-network</code>. Les dépendances du projet ne sont pas restaurées automatiquement.</p>
          <h2>Limites</h2>
          <p>Les six recettes disponibles (ASP.NET Core, Avalonia, React, Next.js, FastAPI et Tauri) sont marquées vérifiées : la CI les génère, les compile et les exerce sur Windows, macOS et Linux (architectures x64, et arm64 pour macOS). Les autres fiches du catalogue sont des références sans génération. Consultez <code>docs/AVANCEMENT.md</code> pour les limites.</p>
        </section>
        """;

    private const string DownloadsPage = """
        <section class="page-heading">
          <p class="eyebrow">Distribution</p>
          <h1>Téléchargements</h1>
        </section>
        <section class="content-panel">
          <h2>Aucun binaire publié</h2>
          <p>Les distributions autonomes ne sont pas encore disponibles. FrameForge ne publie ni ne télécharge de binaire depuis cette page.</p>
          <p>Pour compiler depuis les sources, consultez le README du dépôt et utilisez le SDK .NET 10.</p>
        </section>
        """;

    private const string PrivacyPage = """
        <section class="page-heading">
          <p class="eyebrow">Confidentialité</p>
          <h1>Vos choix restent locaux</h1>
        </section>
        <section class="content-panel">
          <h2>Aucune collecte par le site</h2>
          <p>Ce site statique n'intègre ni télémétrie, ni compte utilisateur, ni script distant. Le compositeur conserve ses choix dans le stockage local du navigateur ; ils ne sont pas envoyés au site.</p>
          <h2>Liens externes</h2>
          <p>Les fiches peuvent ouvrir la documentation officielle du framework choisi. Le navigateur ne contacte ces sites que si vous suivez ces liens.</p>
          <h2>Commandes générées</h2>
          <p>Une commande affichée n'est pas exécutée. Vérifiez son contenu et ses prérequis avant de la lancer dans votre terminal.</p>
        </section>
        """;

    private const string SiteStyles = """
        :root {
          font-family: var(--font-family-sans);
        }
        * { box-sizing: border-box; }
        body { margin: 0; background: var(--bg); color: var(--text); line-height: 1.6; }
        a { color: inherit; }
        .site-header, footer { display: flex; justify-content: space-between; align-items: center; gap: 1.5rem; padding: 1rem max(1.25rem, calc((100% - 72rem) / 2)); background: var(--surface); border-bottom: 1px solid var(--border); }
        .site-header nav, footer nav { display: flex; flex-wrap: wrap; gap: 1rem; }
        .brand { color: var(--brand-text); font-weight: 750; font-size: 1.25rem; text-decoration: none; }
        .brand-logo { display: block; width: 10rem; height: 2rem; }
        .brand-logo-light { display: none; }
        .theme-toggle { flex: 0 0 auto; }
        main { width: min(72rem, calc(100% - 2.5rem)); margin: 0 auto; min-height: 70vh; }
        .hero { padding: clamp(4rem, 10vw, 8rem) 0 4rem; max-width: 52rem; }
        h1 { font-size: clamp(2.4rem, 6vw, 4.5rem); line-height: 1.05; letter-spacing: -.04em; margin: .25rem 0 1rem; }
        h2 { line-height: 1.2; }
        .page-heading { padding: 3.5rem 0 2rem; }
        .eyebrow, .meta, .support-note { color: var(--text-muted); }
        .eyebrow { text-transform: uppercase; letter-spacing: .12em; font-size: .78rem; font-weight: 700; }
        .actions, .section-heading, .card-heading { display: flex; align-items: center; justify-content: space-between; gap: 1rem; }
        .actions { justify-content: flex-start; flex-wrap: wrap; margin: 1.5rem 0; }
        .button { display: inline-flex; align-items: center; justify-content: center; min-height: 2.6rem; padding: .55rem .9rem; border: 1px solid var(--border); border-radius: .5rem; background: var(--surface-raised); color: var(--text); font: inherit; font-weight: 650; text-decoration: none; cursor: pointer; }
        .button.primary { background: var(--brand); color: var(--on-brand); border-color: var(--brand); }
        .button:disabled { opacity: .5; cursor: not-allowed; }
        .cards { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 19rem), 1fr)); gap: 1rem; margin: 1.5rem 0 3rem; }
        .card, .content-panel, .notice { padding: 1.25rem; border: 1px solid var(--border); border-radius: .75rem; background: var(--surface); }
        .card h2 { margin: 0; font-size: 1.2rem; }
        .card p { color: var(--text-muted); }
        .card-heading { align-items: flex-start; }
        .badge { flex: 0 0 auto; padding: .2rem .55rem; background: var(--surface-raised); border: 1px solid var(--border); border-radius: 999px; font-size: .78rem; }
        .text-link { color: var(--brand-text); }
        .notice { margin: 2rem 0; border-left: 4px solid var(--brand); }
        .notice h2 { margin-top: 0; }
        .compact { margin: .5rem 0; padding: .8rem 1rem; }
        .filters { display: flex; align-items: end; gap: 1rem; flex-wrap: wrap; padding: 1rem; border: 1px solid var(--border); border-radius: .75rem; background: var(--surface); }
        .filters p { margin: 0 0 .4rem auto; color: var(--text-muted); }
        label { display: grid; gap: .4rem; font-weight: 650; }
        input, select { width: 100%; min-height: 2.6rem; padding: .5rem .7rem; border: 1px solid var(--border); border-radius: .45rem; background: var(--surface-raised); color: var(--text); font: inherit; }
        .filters input { min-width: min(20rem, 80vw); }
        .filters select { min-width: 14rem; }
        .composer { display: grid; gap: 1.1rem; max-width: 48rem; }
        .composer .checkbox { display: flex; align-items: flex-start; gap: .7rem; }
        .composer .checkbox input { width: 1.1rem; min-height: 1.1rem; margin-top: .3rem; }
        .composer fieldset { display: grid; gap: .75rem; border: 1px solid var(--border); border-radius: .5rem; }
        .composer fieldset[hidden] { display: none; }
        .command-output pre, pre { max-width: 100%; overflow: auto; padding: 1rem; border-radius: .5rem; background: var(--surface-raised); white-space: pre-wrap; overflow-wrap: anywhere; font-family: var(--font-family-mono); }
        .empty-state { color: var(--text-muted); }
        footer { margin-top: 4rem; border-top: 1px solid var(--border); border-bottom: 0; color: var(--text-muted); }
        @media (max-width: 42rem) {
          .site-header, footer { align-items: flex-start; flex-direction: column; }
          .site-header nav { gap: .7rem; }
          .filters p { width: 100%; margin-left: 0; }
        }
        @media (prefers-color-scheme: light) {
          .brand-logo-dark { display: none; }
          .brand-logo-light { display: block; }
        }
        :root[data-theme="dark"] .brand-logo-dark { display: block; }
        :root[data-theme="dark"] .brand-logo-light { display: none; }
        :root[data-theme="light"] .brand-logo-dark { display: none; }
        :root[data-theme="light"] .brand-logo-light { display: block; }
        @media (prefers-contrast: more) {
          a, button, input, select { outline-offset: 3px; }
        }
        """;

    private const string SiteScript = """
        "use strict";
        const themeToggle = document.querySelector("[data-theme-toggle]");
        if (themeToggle) {
          let theme = window.matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark";
          const applyTheme = () => {
            document.documentElement.dataset.theme = theme;
            themeToggle.textContent = theme === "light" ? "Passer au thème sombre" : "Passer au thème clair";
            themeToggle.setAttribute("aria-pressed", String(theme === "light"));
          };
          themeToggle.addEventListener("click", () => {
            theme = theme === "light" ? "dark" : "light";
            applyTheme();
          });
          applyTheme();
        }
        const search = document.querySelector("[data-catalog-search]");
        const category = document.querySelector("[data-catalog-category]");
        const language = document.querySelector("[data-catalog-language]");
        const sort = document.querySelector("[data-catalog-sort]");
        const list = document.querySelector("[data-catalog-list]");
        if (search && category && language && sort && list) {
          const cards = [...list.querySelectorAll("[data-framework-card]")];
          const count = document.querySelector("[data-catalog-count]");
          const empty = document.querySelector("[data-catalog-empty]");
          const collator = new Intl.Collator("fr", { sensitivity: "base", numeric: true });
          const sortCards = () => {
            const direction = sort.value === "name-desc" ? -1 : 1;
            cards
              .map((card, index) => ({ card, index }))
              .sort((a, b) => direction * collator.compare(a.card.dataset.name, b.card.dataset.name) || a.index - b.index)
              .forEach(({ card }) => list.appendChild(card));
          };
          const update = () => {
            const query = search.value.trim().toLocaleLowerCase();
            let visible = 0;
            for (const card of cards) {
              const matchesQuery = card.dataset.search.toLocaleLowerCase().includes(query);
              const matchesCategory = !category.value || card.dataset.category === category.value;
              const matchesLanguage = !language.value || card.dataset.language === language.value;
              card.hidden = !matchesQuery || !matchesCategory || !matchesLanguage;
              if (!card.hidden) visible++;
            }
            count.textContent = `${visible} résultat${visible === 1 ? "" : "s"}`;
            empty.hidden = visible !== 0;
          };
          search.addEventListener("input", update);
          category.addEventListener("change", update);
          language.addEventListener("change", update);
          sort.addEventListener("change", sortCards);
          sortCards();
          update();
        }
        """;

    private const string ComposerScript = """
        "use strict";
        const form = document.querySelector("[data-composer]");
        if (form) {
          const framework = form.querySelector("[data-composer-framework]");
          const system = form.querySelector("[data-composer-system]");
          const systemStatus = form.querySelector("[data-composer-os-status]");
          const name = form.querySelector("[data-composer-name]");
          const directory = form.querySelector("[data-composer-directory]");
          const prerequisitePanels = [...form.querySelectorAll("[data-composer-prerequisites]")];
          const groups = [...form.querySelectorAll("[data-module-group]")];
          const moduleInputs = [...form.querySelectorAll("[data-composer-module]")];
          const modulesMessage = form.querySelector("[data-composer-modules-message]");
          const networkOption = form.querySelector("[data-network-option]");
          const allowNetwork = form.querySelector("[data-composer-network]");
          const output = form.querySelector("[data-composer-output]");
          const copy = form.querySelector("[data-composer-copy]");
          const message = form.querySelector("[data-composer-message]");
          const storageStatus = form.querySelector("[data-composer-storage]");
          const storageKey = "frameforge.composer.v1";
          try {
            const saved = JSON.parse(localStorage.getItem(storageKey) || "null");
            if (saved && typeof saved === "object") {
              if (typeof saved.framework === "string" && [...framework.options].some(option => option.value === saved.framework)) framework.value = saved.framework;
              if (saved.system === "windows" || saved.system === "macos" || saved.system === "linux") system.value = saved.system;
              if (typeof saved.name === "string") name.value = saved.name;
              if (typeof saved.directory === "string") directory.value = saved.directory;
              if (typeof saved.allowNetwork === "boolean") allowNetwork.checked = saved.allowNetwork;
              if (Array.isArray(saved.modules)) {
                for (const group of groups) {
                  if (group.dataset.moduleGroup !== framework.value) continue;
                  for (const input of group.querySelectorAll("[data-composer-module]")) {
                    input.checked = saved.modules.includes(input.value);
                  }
                }
              }
            }
          } catch {
            storageStatus.textContent = "Le stockage local est indisponible ; les choix resteront uniquement sur cette page.";
          }
          const persist = () => {
            try {
              localStorage.setItem(storageKey, JSON.stringify({
                framework: framework.value,
                system: system.value,
                name: name.value,
                directory: directory.value,
                allowNetwork: allowNetwork.checked,
                modules: moduleInputs.filter(input => input.checked).map(input => input.value)
              }));
              storageStatus.textContent = "Vos choix sont conservés uniquement en local dans votre navigateur.";
            } catch {
              storageStatus.textContent = "Le stockage local est indisponible ; les choix resteront uniquement sur cette page.";
            }
          };
          const quote = (value, windows) => windows
            ? `'${value.replaceAll("'", "''")}'`
            : `'${value.replaceAll("'", "'\\''")}'`;
          form.addEventListener("submit", event => event.preventDefault());
          const update = () => {
            const selected = framework.selectedOptions[0];
            const isReference = selected.dataset.support === "Reference";
            const group = groups.find(item => item.dataset.moduleGroup === selected.value);
            const systemName = { windows: "Windows", macos: "macOS", linux: "Linux" }[system.value] || "Système";
            systemStatus.textContent = `${systemName} : Non vérifié — le contrat Core ne déclare pas de prérequis propres à ce système.`;
            for (const panel of prerequisitePanels) {
              panel.hidden = panel.dataset.composerPrerequisites !== selected.value;
            }
            for (const item of groups) {
              item.hidden = item !== group || isReference;
              if (item !== group || isReference) {
                for (const input of item.querySelectorAll("[data-composer-module]")) input.checked = false;
              }
            }
            const chosen = group && !isReference
              ? [...group.querySelectorAll("[data-composer-module]")].filter(input => input.checked)
              : [];
            modulesMessage.textContent = "";
            const requiresNetwork = selected.dataset.requiresNetwork === "true";
            networkOption.hidden = !requiresNetwork;
            message.textContent = requiresNetwork
              ? "La recette déclare un accès réseau ; autorisez-le explicitement avant de générer la commande."
              : "Vérifiez les prérequis affichés avant d'exécuter la commande.";
            if (isReference || selected.dataset.cliGeneration !== "true" || !group) {
              output.textContent = "";
              copy.disabled = true;
              message.textContent = "Non vérifié — aucune commande de création FrameForge générable depuis une recette Core prise en charge.";
              return;
            }
            const baseline = JSON.parse(group.dataset.baseline);
            const resolutions = [baseline, ...chosen.map(input => JSON.parse(input.dataset.resolution))];
            const issues = new Set(resolutions.flatMap(resolution => resolution.Issues.map(issue => issue.Message)));
            for (const input of chosen) {
              for (const pair of JSON.parse(input.dataset.pairs)) {
                if (chosen.some(other => other.value === pair.id)) {
                  for (const issue of pair.issues) issues.add(issue);
                }
              }
            }
            if (issues.size) {
              output.textContent = "";
              copy.disabled = true;
              modulesMessage.textContent = [...issues].join(" ");
              return;
            }
            const requested = new Set(chosen.map(input => input.value));
            const automatic = resolutions.flatMap(resolution => resolution.ResolvedModules)
              .filter(module => !requested.has(module.Id) && !baseline.Modules.includes(module.Id));
            const explanations = new Set(automatic.map(module =>
              `${module.Id} (requis par ${module.RequiredBy.join(", ")})`));
            const notices = [];
            if (baseline.Modules.length) notices.push(`Modules inclus par la recette et ses dépendances : ${baseline.Modules.join(", ")}.`);
            if (explanations.size) notices.push(`Dépendances ajoutées automatiquement : ${[...explanations].join(" ; ")}.`);
            modulesMessage.textContent = notices.join(" ");
            if (!name.value.match(/^[A-Za-z][A-Za-z0-9._-]{0,63}$/)) {
              output.textContent = "";
              copy.disabled = true;
              message.textContent = "Le nom doit commencer par une lettre et ne contenir que lettres, chiffres, point, tiret ou soulignement (64 caractères maximum).";
              return;
            }
            if (/[\r\n]/.test(directory.value)) {
              output.textContent = "";
              copy.disabled = true;
              message.textContent = "Le chemin du dossier parent doit tenir sur une seule ligne.";
              return;
            }
            if (requiresNetwork && !allowNetwork.checked) {
              output.textContent = "";
              copy.disabled = true;
              return;
            }
            const selectedModuleIds = new Set(resolutions.flatMap(resolution =>
              resolution.ResolvedModules.map(module => module.Id)));
            const networkModules = JSON.parse(group.dataset.networkModules || "[]");
            const moduleRequiresNetwork = networkModules.some(id => selectedModuleIds.has(id));
            const commandRequiresNetwork = requiresNetwork || moduleRequiresNetwork;
            networkOption.hidden = !commandRequiresNetwork;
            if (commandRequiresNetwork && !allowNetwork.checked) {
              output.textContent = "";
              copy.disabled = true;
              message.textContent = "La recette ou un module déclaré nécessite un accès réseau ; autorisez-le explicitement.";
              return;
            }
            const windows = system.value === "windows";
            const args = [
              "run",
              "--project",
              "src/FrameForge.Cli",
              "--",
              "new",
              quote(name.value, windows),
              "--template",
              quote(selected.value, windows),
              "--dir",
              quote(directory.value.trim() || ".", windows)
            ];
            if (chosen.length) args.push("--with", quote(chosen.map(input => input.value).join(","), windows));
            if (commandRequiresNetwork) args.push("--allow-network");
            output.textContent = ["dotnet", ...args].join(" ");
            copy.disabled = false;
          };
          form.addEventListener("input", () => { update(); persist(); });
          form.addEventListener("change", () => { update(); persist(); });
          copy.addEventListener("click", async () => {
            try {
              await navigator.clipboard.writeText(output.textContent);
              message.textContent = "Commande copiée. Vérifiez-la avant de l'exécuter.";
            } catch {
              message.textContent = "La copie automatique est indisponible ; sélectionnez la commande et copiez-la manuellement.";
            }
          });
          update();
        }
        """;

    private static string FormatSupport(FrameworkSupportLevel supportLevel) => supportLevel switch
    {
        FrameworkSupportLevel.Verified => "Vérifié",
        FrameworkSupportLevel.Experimental => "Expérimental",
        FrameworkSupportLevel.Reference => "Référence",
        _ => throw new ArgumentOutOfRangeException(nameof(supportLevel), supportLevel, null)
    };

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static void WriteFile(string root, string relativePath, string content)
    {
        var filePath = Path.Combine(root, relativePath);
        var directory = Path.GetDirectoryName(filePath);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(filePath, content, Utf8WithoutBom);
    }

    private static void WriteEmbeddedAsset(string root, string resourceName, string relativePath)
    {
        using var source = typeof(StaticSiteGenerator).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"Ressource intégrée introuvable : {resourceName}");
        var filePath = Path.Combine(root, relativePath);
        var directory = Path.GetDirectoryName(filePath);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        using var destination = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write);
        source.CopyTo(destination);
    }
}
