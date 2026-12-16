using System.CommandLine;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FrameForge.Core;
using FrameForge.Infrastructure;
using Spectre.Console;

namespace FrameForge.Cli;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<FrameworkSupportLevel>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<DockerIntent>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<ResourceIntent>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<ProjectType>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<ModuleOperationKind>(JsonNamingPolicy.CamelCase)
        }
    };

    public static Task<int> Main(string[] args)
    {
        var rootCommand = new RootCommand("FrameForge — boîte à outils locale pour projets de développement.");
        var catalogCommand = new Command("catalog", "Consulter le catalogue local de frameworks.");
        var describeCommand = new Command("describe", "Analyser localement une description de projet.");
        var newCommand = new Command("new", "Générer un projet à partir d'une recette disponible.");
        var doctorCommand = new Command("doctor", "Vérifier les prérequis locaux des recettes disponibles.");
        var templateCommand = new Command("template", "Gérer les préréglages locaux de projets.");
        var projectCommand = new Command("project", "Gérer les projets locaux et leurs scripts sûrs.");
        var configCommand = new Command("config", "Lire ou modifier les préférences locales.");
        var instanceCommand = new Command("instance", "Gérer une instance auto-hébergée.");
        var instanceLoginCommand = new Command("login", "Connecter une instance avec une clé conservée dans le trousseau natif.");
        var instanceStatusCommand = new Command("status", "Afficher l’état local de l’instance.");
        var instanceSyncCommand = new Command("sync", "Synchroniser en lecture seule les données déclaratives.");
        var instanceLogoutCommand = new Command("logout", "Supprimer la clé et le cache de l’instance.");
        var instanceUrlArgument = new Argument<string>("url");
        var instanceStdinOption = new Option<bool>("--stdin") { Description = "Lire la clé sur l’entrée standard." };
        var instanceJsonOption = new Option<bool>("--json") { Description = "Afficher l’état au format JSON." };
        var instanceSyncJsonOption = new Option<bool>("--json") { Description = "Afficher le résultat de synchronisation au format JSON." };
        var instanceTestOption = new Option<bool>("--test") { Description = "Tester réellement l’authentification." };
        instanceLoginCommand.Arguments.Add(instanceUrlArgument);
        instanceLoginCommand.Options.Add(instanceStdinOption);
        instanceStatusCommand.Options.Add(instanceJsonOption);
        instanceStatusCommand.Options.Add(instanceTestOption);
        instanceSyncCommand.Options.Add(instanceSyncJsonOption);
        var completionCommand = new Command("completion", "Générer une complétion de commandes pour un shell.");
        var listCommand = new Command("list", "Afficher les frameworks disponibles.");
        var searchCommand = new Command("search", "Rechercher dans les fiches du catalogue.");
        var showCommand = new Command("show", "Afficher une fiche du catalogue.");
        var modulesCommand = new Command("modules", "Consulter les modules déclaratifs disponibles.");
        var modulesListCommand = new Command("list", "Afficher les modules disponibles.");
        var modulesShowCommand = new Command("show", "Afficher un module et ses opérations déclaratives.");
        var templateListCommand = new Command("list", "Afficher les recettes et préréglages de projet.");
        var templateSaveCommand = new Command("save", "Enregistrer un préréglage local à partir d'une recette intégrée.");
        var templateExportCommand = new Command("export", "Exporter un préréglage local en JSON.");
        var templateImportCommand = new Command("import", "Importer et valider un préréglage JSON.");
        var projectListCommand = new Command("list", "Afficher les projets locaux enregistrés.");
        var projectAddCommand = new Command("add", "Ajouter un dossier existant à l'historique local.");
        var projectRemoveCommand = new Command("remove", "Retirer un projet de l'historique sans supprimer ses fichiers.");
        var projectRunCommand = new Command("run", "Lancer une opération prédéfinie dans un projet .NET ou Vite.");
        var configGetCommand = new Command("get", "Afficher une préférence ou toute la configuration.");
        var configSetCommand = new Command("set", "Modifier une préférence locale prise en charge.");
        var queryArgument = new Argument<string>("query");
        var idArgument = new Argument<string>("id");
        var moduleIdArgument = new Argument<string>("id");
        var descriptionArgument = new Argument<string>("description");
        var projectNameArgument = new Argument<string>("name");
        var templateSaveIdArgument = new Argument<string>("id");
        var templateExportIdArgument = new Argument<string>("id");
        var templateImportPathArgument = new Argument<string>("path");
        var projectAddPathArgument = new Argument<string>("path");
        var projectRemovePathArgument = new Argument<string>("path");
        var projectScriptArgument = new Argument<string>("script");
        var completionShellArgument = new Argument<string>("shell");
        var configGetKeyArgument = new Argument<string?>("key")
        {
            Arity = ArgumentArity.ZeroOrOne
        };
        var configSetKeyArgument = new Argument<string>("key");
        var configSetValueArgument = new Argument<string>("value");
        var templateOption = new Option<string>("--template")
        {
            Description = "Identifiant du modèle, éventuellement suivi de @version."
        };
        var directoryOption = new Option<string?>("--dir")
        {
            Description = "Dossier parent de destination. Par défaut : dossier courant."
        };
        var dryRunOption = new Option<bool>("--dry-run")
        {
            Description = "Afficher le plan sans créer de fichiers."
        };
        var allowNetworkOption = new Option<bool>("--allow-network")
        {
            Description = "Autoriser explicitement les accès réseau déclarés par le plan."
        };
        var yesOption = new Option<bool>("--yes")
        {
            Description = "Confirmer la génération après affichage du plan."
        };
        var nonInteractiveOption = new Option<bool>("--non-interactive")
        {
            Description = "Ne jamais demander de confirmation ; exige --yes pour générer."
        };
        var modulesOption = new Option<string?>("--with")
        {
            Description = "Identifiants des modules à inclure, séparés par des virgules."
        };
        var architectureOption = new Option<string?>("--architecture")
        {
            Description = "Architecture déclarée par la recette."
        };
        var licenseOption = new Option<string?>("--license")
        {
            Description = "Licence déclarée par la recette (MIT), avec titulaire et année explicites."
        };
        var copyrightHolderOption = new Option<string?>("--copyright-holder")
        {
            Description = "Titulaire exact du copyright pour la licence."
        };
        var copyrightYearOption = new Option<string?>("--copyright-year")
        {
            Description = "Année du copyright pour la licence."
        };
        var initializeGitOption = new Option<bool>("--init-git")
        {
            Description = "Initialiser explicitement un dépôt Git local si la recette l'autorise."
        };
        var packageOption = new Option<string[]>("--package")
        {
            Description = "Paquet supplémentaire id[@version] (NuGet ou npm selon la recette), répétable. Sans version, --allow-network résout la dernière version stable du registre officiel.",
            AllowMultipleArgumentsPerToken = false
        };
        var devPackageOption = new Option<string[]>("--dev-package")
        {
            Description = "Paquet npm de développement id[@version], répétable (recettes npm uniquement).",
            AllowMultipleArgumentsPerToken = false
        };
        var listJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher les résultats au format JSON."
        };
        var searchJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher les résultats au format JSON."
        };
        var showJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher la fiche au format JSON."
        };
        var modulesListJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher les modules au format JSON."
        };
        var modulesShowJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher le module au format JSON."
        };
        var describeJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher l'analyse au format JSON."
        };
        var doctorJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher le diagnostic au format JSON."
        };
        var doctorFixOption = new Option<bool>("--fix")
        {
            Description = "Préparer puis appliquer les corrections automatiques prises en charge."
        };
        var doctorDryRunOption = new Option<bool>("--dry-run")
        {
            Description = "Afficher le plan de correction sans rien exécuter."
        };
        var doctorYesOption = new Option<bool>("--yes")
        {
            Description = "Confirmer explicitement les corrections, y compris celles nécessitant le réseau."
        };
        var templateRecipeOption = new Option<string?>("--template")
        {
            Description = "Recette intégrée à enregistrer, sous la forme id[@version]."
        };
        var templateNameOption = new Option<string?>("--name")
        {
            Description = "Nom lisible du préréglage ; par défaut, son identifiant."
        };
        var templateModulesOption = new Option<string?>("--with")
        {
            Description = "Identifiants des modules à inclure, séparés par des virgules."
        };
        var templateListJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher la liste au format JSON."
        };
        var templateExportOutputOption = new Option<string?>("--output")
        {
            Description = "Chemin du fichier JSON à créer, qui ne doit pas déjà exister."
        };
        var projectListJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher la liste au format JSON."
        };
        var projectRunPathOption = new Option<string?>("--project")
        {
            Description = "Dossier du projet ; par défaut, le dossier courant."
        };
        var projectRunDryRunOption = new Option<bool>("--dry-run")
        {
            Description = "Afficher l'exécutable et ses arguments sans lancer le processus."
        };
        var configJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher le résultat au format JSON."
        };

        listCommand.Options.Add(listJsonOption);
        searchCommand.Arguments.Add(queryArgument);
        searchCommand.Options.Add(searchJsonOption);
        showCommand.Arguments.Add(idArgument);
        showCommand.Options.Add(showJsonOption);
        modulesListCommand.Options.Add(modulesListJsonOption);
        modulesShowCommand.Arguments.Add(moduleIdArgument);
        modulesShowCommand.Options.Add(modulesShowJsonOption);
        var describeAiOption = new Option<string?>("--ai")
        {
            Description = "Affiner avec le fournisseur d'IA configuré (voir « ai providers »). Désactivé par défaut."
        };
        var describeConfirmSendOption = new Option<bool>("--confirm-send")
        {
            Description = "Confirmer l'envoi de la description à un service distant après avoir vu le texte exact."
        };
        describeCommand.Options.Add(describeAiOption);
        describeCommand.Options.Add(describeConfirmSendOption);
        describeCommand.Arguments.Add(descriptionArgument);
        describeCommand.Options.Add(describeJsonOption);
        newCommand.Arguments.Add(projectNameArgument);
        newCommand.Options.Add(templateOption);
        newCommand.Options.Add(directoryOption);
        newCommand.Options.Add(dryRunOption);
        newCommand.Options.Add(allowNetworkOption);
        newCommand.Options.Add(yesOption);
        newCommand.Options.Add(nonInteractiveOption);
        newCommand.Options.Add(modulesOption);
        newCommand.Options.Add(architectureOption);
        newCommand.Options.Add(licenseOption);
        newCommand.Options.Add(copyrightHolderOption);
        newCommand.Options.Add(copyrightYearOption);
        newCommand.Options.Add(initializeGitOption);
        newCommand.Options.Add(packageOption);
        newCommand.Options.Add(devPackageOption);
        doctorCommand.Options.Add(doctorJsonOption);
        doctorCommand.Options.Add(doctorFixOption);
        doctorCommand.Options.Add(doctorDryRunOption);
        doctorCommand.Options.Add(doctorYesOption);
        templateListCommand.Options.Add(templateListJsonOption);
        templateSaveCommand.Arguments.Add(templateSaveIdArgument);
        templateSaveCommand.Options.Add(templateRecipeOption);
        templateSaveCommand.Options.Add(templateNameOption);
        templateSaveCommand.Options.Add(templateModulesOption);
        templateExportCommand.Arguments.Add(templateExportIdArgument);
        templateExportCommand.Options.Add(templateExportOutputOption);
        templateImportCommand.Arguments.Add(templateImportPathArgument);
        projectListCommand.Options.Add(projectListJsonOption);
        projectAddCommand.Arguments.Add(projectAddPathArgument);
        projectRemoveCommand.Arguments.Add(projectRemovePathArgument);
        projectRunCommand.Arguments.Add(projectScriptArgument);
        projectRunCommand.Options.Add(projectRunPathOption);
        projectRunCommand.Options.Add(projectRunDryRunOption);
        configGetCommand.Arguments.Add(configGetKeyArgument);
        configGetCommand.Options.Add(configJsonOption);
        configSetCommand.Arguments.Add(configSetKeyArgument);
        configSetCommand.Arguments.Add(configSetValueArgument);
        completionCommand.Arguments.Add(completionShellArgument);

        listCommand.SetAction(parseResult =>
        {
            var catalog = LoadCatalog();
            if (catalog is null)
            {
                return 1;
            }

            DisplayFrameworks(catalog.Frameworks, parseResult.GetValue(listJsonOption));
            return 0;
        });

        searchCommand.SetAction(parseResult =>
        {
            var catalog = LoadCatalog();
            if (catalog is null)
            {
                return 1;
            }

            var query = parseResult.GetValue(queryArgument);
            if (string.IsNullOrWhiteSpace(query))
            {
                AnsiConsole.MarkupLine("[red]Un terme de recherche non vide est nécessaire.[/]");
                return 2;
            }

            var results = catalog.Search(query);
            DisplayFrameworks(results, parseResult.GetValue(searchJsonOption));
            return 0;
        });

        showCommand.SetAction(parseResult =>
        {
            var catalog = LoadCatalog();
            if (catalog is null)
            {
                return 1;
            }

            var id = parseResult.GetValue(idArgument);
            if (string.IsNullOrWhiteSpace(id))
            {
                AnsiConsole.MarkupLine("[red]L'identifiant du framework est obligatoire.[/]");
                return 2;
            }

            var framework = catalog.FindById(id);
            if (framework is null)
            {
                AnsiConsole.MarkupLine($"[red]Framework introuvable : {Markup.Escape(id)}[/]");
                return 2;
            }

            if (parseResult.GetValue(showJsonOption))
            {
                Console.WriteLine(JsonSerializer.Serialize(framework, JsonOptions));
            }
            else
            {
                AnsiConsole.MarkupLine($"[bold]{Markup.Escape(framework.Name)}[/] [grey]({Markup.Escape(framework.Id)})[/]");
                AnsiConsole.MarkupLine($"Langage : {Markup.Escape(framework.Language)}");
                AnsiConsole.MarkupLine($"Catégorie : {Markup.Escape(framework.Category)}");
                AnsiConsole.MarkupLine($"Support : {Markup.Escape(FormatSupport(framework.SupportLevel))}");
                AnsiConsole.MarkupLine(Markup.Escape(framework.Description));
                AnsiConsole.MarkupLine($"Documentation : {Markup.Escape(framework.DocumentationUrl)}");
                AnsiConsole.MarkupLine($"Commande officielle : [green]{Markup.Escape(framework.CreationCommand)}[/]");
            }

            return 0;
        });

        modulesListCommand.SetAction(parseResult =>
        {
            var catalog = LoadModuleCatalog();
            if (catalog is null)
            {
                return 1;
            }

            DisplayModules(catalog.Modules, parseResult.GetValue(modulesListJsonOption));
            return 0;
        });

        modulesShowCommand.SetAction(parseResult =>
        {
            var catalog = LoadModuleCatalog();
            if (catalog is null)
            {
                return 1;
            }

            var id = parseResult.GetValue(moduleIdArgument);
            if (string.IsNullOrWhiteSpace(id))
            {
                AnsiConsole.MarkupLine("[red]L'identifiant du module est obligatoire.[/]");
                return 2;
            }

            var module = catalog.FindById(id);
            if (module is null)
            {
                AnsiConsole.MarkupLine($"[red]Module introuvable : {Markup.Escape(id)}[/]");
                return 2;
            }

            if (parseResult.GetValue(modulesShowJsonOption))
            {
                Console.WriteLine(JsonSerializer.Serialize(module, JsonOptions));
            }
            else
            {
                DisplayModule(module);
            }

            return 0;
        });

        describeCommand.SetAction(async (parseResult, cancellationToken) =>
        {
            var description = parseResult.GetValue(descriptionArgument);
            if (string.IsNullOrWhiteSpace(description))
            {
                AnsiConsole.MarkupLine("[red]La description du projet est obligatoire.[/]");
                return 2;
            }

            var catalog = LoadCatalog();
            if (catalog is null)
            {
                return 1;
            }

            var analysis = ProjectDescriptionAnalyzer.Analyze(description, catalog);
            var recommendations = new List<(
                FrameworkDefinition Framework,
                string Reason,
                IReadOnlyList<string> Alternatives,
                IReadOnlyList<string> Prerequisites)>();
            foreach (var recommendation in analysis.Recommendations)
            {
                var framework = catalog.FindById(recommendation.FrameworkId);
                if (framework is not null)
                {
                    recommendations.Add((
                        framework,
                        recommendation.Reason,
                        recommendation.Alternatives,
                        recommendation.Prerequisites));
                }
            }

            AiSuggestion? aiSuggestion = null;
            var aiProvider = parseResult.GetValue(describeAiOption);
            if (!string.IsNullOrWhiteSpace(aiProvider))
            {
                var (aiExit, suggestion) = await AiCommands.RefineAsync(
                    AiService.CreateDefault(), aiProvider, description, catalog,
                    parseResult.GetValue(describeConfirmSendOption), cancellationToken);
                if (aiExit != 0)
                {
                    return aiExit;
                }

                aiSuggestion = suggestion;
            }

            if (parseResult.GetValue(describeJsonOption))
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    Ai = aiSuggestion,
                    Recommendations = recommendations.Select(recommendation => new
                    {
                        recommendation.Framework,
                        recommendation.Reason,
                        recommendation.Alternatives,
                        recommendation.Prerequisites
                    }),
                    analysis.ProjectTypes,
                    analysis.Languages,
                    analysis.ModuleIntents,
                    analysis.ServiceIntents,
                    analysis.RecognizedTerms,
                    analysis.DockerIntent
                }, JsonOptions));
                return 0;
            }

            if (analysis.ProjectTypes.Count > 0)
            {
                AnsiConsole.MarkupLine(
                    $"Type(s) détecté(s) : {Markup.Escape(string.Join(", ", analysis.ProjectTypes.Select(ProjectDescriptionAnalyzer.FormatProjectType)))}");
            }

            if (analysis.Languages.Count > 0)
            {
                AnsiConsole.MarkupLine($"Langages détectés : {Markup.Escape(string.Join(", ", analysis.Languages))}");
            }

            if (analysis.RecognizedTerms.Count > 0)
            {
                AnsiConsole.MarkupLine(
                    $"Mots compris : {Markup.Escape(string.Join(", ", analysis.RecognizedTerms))}");
            }

            foreach (var module in analysis.ModuleIntents)
            {
                AnsiConsole.MarkupLine(
                    $"Module {Markup.Escape(module.Name)} : {FormatResourceIntent(module.Intent)}.");
            }

            foreach (var service in analysis.ServiceIntents)
            {
                AnsiConsole.MarkupLine(
                    $"Service {Markup.Escape(service.Name)} : {FormatResourceIntent(service.Intent)}.");
            }

            if (recommendations.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]Aucun framework du catalogue ne correspond aux mots-clés reconnus.[/]");
            }
            else
            {
                foreach (var recommendation in recommendations)
                {
                    var alternatives = recommendation.Alternatives.Count == 0
                        ? string.Empty
                        : $" Alternatives : {Markup.Escape(string.Join(", ", recommendation.Alternatives))}.";
                    var prerequisites = recommendation.Prerequisites.Count == 0
                        ? string.Empty
                        : $" Prérequis : {Markup.Escape(string.Join(", ", recommendation.Prerequisites))}.";
                    AnsiConsole.MarkupLine(
                        $"[bold]{Markup.Escape(recommendation.Framework.Name)}[/] — {Markup.Escape(recommendation.Reason)} " +
                        $"[grey]({Markup.Escape(FormatSupport(recommendation.Framework.SupportLevel))})[/]" +
                        $"{alternatives}{prerequisites}");
                }
            }

            AnsiConsole.MarkupLine($"Docker : {Markup.Escape(FormatDockerIntent(analysis.DockerIntent))}");
            AnsiConsole.MarkupLine("Analyse locale par mots-clés ; les recommandations ne génèrent aucun projet.");
            if (aiSuggestion is not null)
            {
                AiCommands.PrintSuggestion(aiSuggestion);
            }

            return 0;
        });

        newCommand.SetAction(parseResult =>
        {
            var projectName = parseResult.GetValue(projectNameArgument);
            var templateId = parseResult.GetValue(templateOption);
            var outputDirectory = parseResult.GetValue(directoryOption) ?? Environment.CurrentDirectory;
            var moduleIds = (parseResult.GetValue(modulesOption) ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (string.IsNullOrWhiteSpace(projectName) || string.IsNullOrWhiteSpace(templateId))
            {
                AnsiConsole.MarkupLine("[red]Les arguments name et --template sont obligatoires.[/]");
                return Task.FromResult(2);
            }

            return RunGenerationAsync(
                projectName,
                templateId,
                outputDirectory,
                parseResult.GetValue(dryRunOption),
                parseResult.GetValue(allowNetworkOption),
                parseResult.GetValue(yesOption),
                parseResult.GetValue(nonInteractiveOption),
                moduleIds,
                new ProjectGenerationOptions(
                    parseResult.GetValue(initializeGitOption),
                    parseResult.GetValue(architectureOption),
                    parseResult.GetValue(licenseOption),
                    parseResult.GetValue(copyrightHolderOption),
                    parseResult.GetValue(copyrightYearOption)),
                parseResult.GetValue(packageOption) ?? [],
                parseResult.GetValue(devPackageOption) ?? []);
        });

        doctorCommand.Subcommands.Add(OfficialToolVersionCommands.Create());
        doctorCommand.SetAction(parseResult =>
            RunDoctorAsync(
                parseResult.GetValue(doctorJsonOption),
                parseResult.GetValue(doctorFixOption),
                parseResult.GetValue(doctorDryRunOption),
                parseResult.GetValue(doctorYesOption)));
        templateListCommand.SetAction(parseResult =>
            DisplayTemplatePresets(parseResult.GetValue(templateListJsonOption)));
        templateSaveCommand.SetAction(parseResult =>
            SaveTemplatePreset(
                parseResult.GetValue(templateSaveIdArgument),
                parseResult.GetValue(templateNameOption),
                parseResult.GetValue(templateRecipeOption),
                parseResult.GetValue(templateModulesOption)));
        templateExportCommand.SetAction(parseResult =>
            ExportTemplatePreset(
                parseResult.GetValue(templateExportIdArgument),
                parseResult.GetValue(templateExportOutputOption)));
        templateImportCommand.SetAction(parseResult =>
            ImportTemplatePreset(parseResult.GetValue(templateImportPathArgument)));
        projectListCommand.SetAction(async parseResult =>
            await DisplayProjectsAsync(parseResult.GetValue(projectListJsonOption)));
        projectAddCommand.SetAction(async parseResult =>
            await AddProjectAsync(parseResult.GetValue(projectAddPathArgument)));
        projectRemoveCommand.SetAction(async parseResult =>
            await RemoveProjectAsync(parseResult.GetValue(projectRemovePathArgument)));
        projectRunCommand.SetAction(async parseResult =>
            await RunProjectScriptAsync(
                parseResult.GetValue(projectScriptArgument),
                parseResult.GetValue(projectRunPathOption),
                parseResult.GetValue(projectRunDryRunOption)));
        configGetCommand.SetAction(async parseResult =>
            await DisplayConfigurationAsync(
                parseResult.GetValue(configGetKeyArgument),
                parseResult.GetValue(configJsonOption)));
        configSetCommand.SetAction(async parseResult =>
            await SetConfigurationAsync(
                parseResult.GetValue(configSetKeyArgument),
                parseResult.GetValue(configSetValueArgument)));
        completionCommand.SetAction(parseResult =>
            WriteShellCompletion(parseResult.GetValue(completionShellArgument)));
        instanceLoginCommand.SetAction(async parseResult =>
            await RunInstanceAsync("login", parseResult.GetValue(instanceUrlArgument), parseResult.GetValue(instanceStdinOption), false, false));
        instanceStatusCommand.SetAction(async parseResult =>
            await RunInstanceAsync("status", null, false, parseResult.GetValue(instanceJsonOption), parseResult.GetValue(instanceTestOption)));
        instanceSyncCommand.SetAction(async parseResult =>
            await RunInstanceAsync("sync", null, false, parseResult.GetValue(instanceSyncJsonOption), false));
        instanceLogoutCommand.SetAction(async _ => await RunInstanceAsync("logout", null, false, false, false));
        instanceCommand.Subcommands.Add(instanceLoginCommand);
        instanceCommand.Subcommands.Add(instanceStatusCommand);
        instanceCommand.Subcommands.Add(instanceSyncCommand);
        instanceCommand.Subcommands.Add(instanceLogoutCommand);
        instanceCommand.Subcommands.Add(RemoteRecipeCommands.Create());

        catalogCommand.Subcommands.Add(listCommand);
        catalogCommand.Subcommands.Add(searchCommand);
        catalogCommand.Subcommands.Add(showCommand);
        modulesCommand.Subcommands.Add(modulesListCommand);
        modulesCommand.Subcommands.Add(modulesShowCommand);
        catalogCommand.Subcommands.Add(modulesCommand);
        templateCommand.Subcommands.Add(templateListCommand);
        templateCommand.Subcommands.Add(templateSaveCommand);
        templateCommand.Subcommands.Add(templateExportCommand);
        templateCommand.Subcommands.Add(templateImportCommand);
        projectCommand.Subcommands.Add(projectListCommand);
        projectCommand.Subcommands.Add(projectAddCommand);
        projectCommand.Subcommands.Add(projectRemoveCommand);
        projectCommand.Subcommands.Add(projectRunCommand);
        configCommand.Subcommands.Add(configGetCommand);
        configCommand.Subcommands.Add(configSetCommand);
        rootCommand.Subcommands.Add(catalogCommand);
        rootCommand.Subcommands.Add(describeCommand);
        rootCommand.Subcommands.Add(AiCommands.Create());
        rootCommand.Subcommands.Add(newCommand);
        rootCommand.Subcommands.Add(doctorCommand);
        rootCommand.Subcommands.Add(templateCommand);
        rootCommand.Subcommands.Add(projectCommand);
        rootCommand.Subcommands.Add(configCommand);
        rootCommand.Subcommands.Add(ToolCommands.Create());
        rootCommand.Subcommands.Add(SetupCommands.Create());
        rootCommand.Subcommands.Add(DependencyCommands.Create());
        rootCommand.Subcommands.Add(ServiceCommands.Create());
        rootCommand.Subcommands.Add(instanceCommand);
        rootCommand.Subcommands.Add(completionCommand);

        rootCommand.SetAction(_ =>
            AnsiConsole.MarkupLine(
                "FrameForge — commandes disponibles : [bold]catalog[/], [bold]describe[/], [bold]new[/], [bold]doctor[/], [bold]template[/], [bold]project[/], [bold]config[/], [bold]deps[/], [bold]tools[/], [bold]setup[/], [bold]services[/], [bold]instance[/], [bold]ai[/] et [bold]completion[/]."));

        // Les paquets npm à portée (@scope/nom) ne doivent pas être lus comme des fichiers de réponse.
        return rootCommand.Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null }).InvokeAsync();
    }

    private static async Task<int> RunInstanceAsync(string action, string? url, bool stdin, bool json, bool test)
    {
        try
        {
            var client = InstanceClient.CreateDefault();
            switch (action)
            {
                case "login":
                    InstanceClient.ValidateUrl(url ?? "");
                    var key = stdin ? await ReadInstanceKeyFromStdinAsync() : ReadInstanceKey();
                    var login = await client.LoginAsync(url!, key ?? "");
                    Console.WriteLine("Connexion authentifiée enregistrée dans le trousseau natif.");
                    if (login.PreviousSecretCleanupFailed)
                        Console.Error.WriteLine("Attention : l’ancienne clé reste dans le trousseau ; retirez-la manuellement.");
                    break;
                case "status":
                    var status = await client.StatusAsync(test);
                    if (json) Console.WriteLine(JsonSerializer.Serialize(status, JsonOptions));
                    else Console.WriteLine(status is null ? "Aucune instance connectée." : $"Instance : {status.Url} ; curseur : {status.Cursor} ; documents : {status.Documents}." + (test ? " Authentification vérifiée." : ""));
                    break;
                case "sync":
                    var synced = await client.SyncAsync();
                    if (json) Console.WriteLine(JsonSerializer.Serialize(synced, JsonOptions));
                    else Console.WriteLine($"Synchronisation en lecture seule : {synced.Documents} documents, curseur {synced.Cursor}.");
                    break;
                case "logout":
                    await client.LogoutAsync();
                    Console.WriteLine("Instance déconnectée et cache supprimé.");
                    break;
            }
            return 0;
        }
        catch (InstanceLoginRollbackException)
        {
            Console.Error.WriteLine("Connexion non enregistrée. La nouvelle clé peut rester dans le trousseau ; vérifiez-la manuellement.");
            return 1;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Opération d’instance impossible. Vérifiez l’URL, la connexion, la clé, le trousseau et la protection des lectures du serveur.");
            return 1;
        }
    }

    private static string ReadInstanceKey()
    {
        if (Console.IsInputRedirected) throw new InvalidOperationException("Utilisez --stdin pour l’entrée redirigée.");
        Console.Error.Write("Clé d’accès : ");
        var value = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace && value.Length > 0) value.Length--;
            else if (!char.IsControl(key.KeyChar) && value.Length < 1024) value.Append(key.KeyChar);
        }
        Console.Error.WriteLine();
        return value.ToString();
    }

    private static async Task<string> ReadInstanceKeyFromStdinAsync()
    {
        var value = new System.Text.StringBuilder();
        var character = new char[1];
        while (await Console.In.ReadAsync(character) != 0 && character[0] != '\n')
        {
            if (character[0] == '\r') continue;
            if (value.Length >= 1024) throw new InvalidOperationException("Clé trop longue.");
            value.Append(character[0]);
        }
        return value.ToString();
    }

    private static FrameworkCatalog? LoadCatalog()
    {
        var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json");
        try
        {
            using var stream = File.OpenRead(catalogPath);
            var catalog = FrameworkCatalog.Load(stream);
            try
            {
                catalog.AddPersonalRecipes(new LocalFrameworkRecipeStore().List());
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or JsonException or ArgumentException)
            {
                Console.Error.WriteLine($"Impossible de lire les recettes personnelles : {exception.Message}");
            }
            return catalog;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException
            or UnauthorizedAccessException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible de charger le catalogue local : {Markup.Escape(exception.Message)}[/]");
            return null;
        }
    }

    private static ModuleCatalog? LoadModuleCatalog()
    {
        var frameworkCatalog = LoadCatalog();
        if (frameworkCatalog is null)
        {
            return null;
        }

        var moduleDirectory = Path.Combine(AppContext.BaseDirectory, "catalog", "modules");
        try
        {
            return ModuleCatalog.LoadDirectory(moduleDirectory, frameworkCatalog);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible de charger le catalogue de modules : {Markup.Escape(exception.Message)}[/]");
            return null;
        }
    }

    private sealed record TemplateListItem(
        string Id,
        string Name,
        string RecipeId,
        string RecipeVersion,
        IReadOnlyList<string> ModuleIds,
        string Source);

    private static int DisplayTemplatePresets(bool asJson)
    {
        try
        {
            var builtInRecipes = RecipeCatalog.LoadEmbedded().Recipes
                .Select(recipe => new TemplateListItem(
                    $"{recipe.Id}@{recipe.Version}",
                    recipe.Name,
                    recipe.Id,
                    recipe.Version,
                    recipe.Modules,
                    "intégré"))
                .ToArray();
            var localPresets = new LocalProjectTemplateStore().List()
                .Select(preset => new TemplateListItem(
                    preset.Id,
                    preset.Name,
                    preset.RecipeId,
                    preset.RecipeVersion,
                    preset.ModuleIds,
                    "local"))
                .ToArray();

            if (asJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    BuiltInRecipes = builtInRecipes,
                    LocalPresets = localPresets
                }, JsonOptions));
                return 0;
            }

            var table = new Table()
                .AddColumn("Identifiant")
                .AddColumn("Nom")
                .AddColumn("Recette")
                .AddColumn("Version")
                .AddColumn("Modules")
                .AddColumn("Source");
            foreach (var template in builtInRecipes.Concat(localPresets))
            {
                table.AddRow(
                    Markup.Escape(template.Id),
                    Markup.Escape(template.Name),
                    Markup.Escape(template.RecipeId),
                    Markup.Escape(template.RecipeVersion),
                    Markup.Escape(template.ModuleIds.Count == 0 ? "—" : string.Join(", ", template.ModuleIds)),
                    Markup.Escape(template.Source));
            }

            AnsiConsole.Write(table);
            return 0;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible de lire les modèles : {Markup.Escape(exception.Message)}[/]");
            return 1;
        }
    }

    private static int SaveTemplatePreset(
        string? id,
        string? name,
        string? recipeReference,
        string? requestedModules)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(recipeReference))
        {
            AnsiConsole.MarkupLine("[red]L’identifiant et l’option --template sont obligatoires.[/]");
            return 2;
        }

        try
        {
            var (recipeId, requestedVersion) = ParseTemplateReference(recipeReference);
            var recipe = RecipeCatalog.LoadEmbedded().FindById(recipeId);
            if (recipe is null)
            {
                AnsiConsole.MarkupLine($"[red]Recette intégrée inconnue : {Markup.Escape(recipeId)}[/]");
                return 2;
            }

            if (requestedVersion is not null
                && !string.Equals(requestedVersion, recipe.Version, StringComparison.Ordinal))
            {
                AnsiConsole.MarkupLine(
                    $"[red]Version indisponible pour « {Markup.Escape(recipeId)} » : {Markup.Escape(requestedVersion)}.[/]");
                return 2;
            }

            var moduleIds = (requestedModules ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var preset = new ProjectTemplatePreset(
                ProjectTemplatePreset.CurrentSchemaVersion,
                id,
                string.IsNullOrWhiteSpace(name) ? id : name,
                recipe.Id,
                recipe.Version,
                moduleIds);
            new LocalProjectTemplateStore().Save(preset);
            AnsiConsole.MarkupLine(
                $"Préréglage local enregistré : [bold]{Markup.Escape(preset.Id)}[/] ({Markup.Escape(recipe.Id)}@{Markup.Escape(recipe.Version)}).");
            return 0;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException
                or ArgumentException or NotSupportedException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible d’enregistrer le préréglage : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    private static int ExportTemplatePreset(string? id, string? outputPath)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(outputPath))
        {
            AnsiConsole.MarkupLine("[red]L’identifiant et l’option --output sont obligatoires.[/]");
            return 2;
        }

        try
        {
            new LocalProjectTemplateStore().Export(id, outputPath);
            AnsiConsole.MarkupLine($"Préréglage exporté vers {Markup.Escape(Path.GetFullPath(outputPath))}.");
            return 0;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible d’exporter le préréglage : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    private static int ImportTemplatePreset(string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            AnsiConsole.MarkupLine("[red]Le chemin JSON à importer est obligatoire.[/]");
            return 2;
        }

        try
        {
            var preset = new LocalProjectTemplateStore().Import(sourcePath);
            AnsiConsole.MarkupLine(
                $"Préréglage importé et validé : [bold]{Markup.Escape(preset.Id)}[/].");
            return 0;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException
                or ArgumentException or NotSupportedException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible d’importer le préréglage : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    private static async Task<int> DisplayProjectsAsync(bool asJson)
    {
        try
        {
            var projects = await LoadProjectHistoryAsync();
            if (asJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(projects, JsonOptions));
                return 0;
            }

            var table = new Table()
                .AddColumn("Projet")
                .AddColumn("Recette")
                .AddColumn("Dossier")
                .AddColumn("Ajouté");
            foreach (var project in projects)
            {
                table.AddRow(
                    Markup.Escape(project.ProjectName),
                    Markup.Escape(project.TemplateId),
                    Markup.Escape(project.ProjectPath),
                    Markup.Escape(project.GeneratedAt.ToLocalTime().ToString(
                        "g",
                        CultureInfo.GetCultureInfo("fr-FR"))));
            }

            AnsiConsole.Write(table);
            return 0;
        }
        catch (Exception exception) when (IsProjectStoreException(exception))
        {
            AnsiConsole.MarkupLine($"[red]Impossible de lire les projets locaux : {Markup.Escape(exception.Message)}[/]");
            return 1;
        }
    }

    private static async Task<int> AddProjectAsync(string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            AnsiConsole.MarkupLine("[red]Le chemin du projet est obligatoire.[/]");
            return 2;
        }

        try
        {
            var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectPath));
            if (!Directory.Exists(fullPath))
            {
                AnsiConsole.MarkupLine($"[red]Le dossier du projet n'existe pas : {Markup.Escape(fullPath)}[/]");
                return 2;
            }

            if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) != 0)
            {
                AnsiConsole.MarkupLine("[red]Un projet ne peut pas être un lien symbolique.[/]");
                return 2;
            }

            var project = new RecentProject(
                Path.GetFileName(fullPath),
                ReadProjectTemplateId(fullPath),
                fullPath,
                DateTimeOffset.UtcNow);
            var store = await InitializeProjectHistoryStoreAsync();
            await store.RecordAsync(project);
            AnsiConsole.MarkupLine($"Projet ajouté à l'historique local : [bold]{Markup.Escape(project.ProjectName)}[/].");
            return 0;
        }
        catch (Exception exception) when (IsProjectStoreException(exception) || exception is JsonException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible d'ajouter le projet : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    private static async Task<int> RemoveProjectAsync(string? projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            AnsiConsole.MarkupLine("[red]Le chemin du projet est obligatoire.[/]");
            return 2;
        }

        try
        {
            var fullPath = Path.GetFullPath(projectPath);
            var store = await InitializeProjectHistoryStoreAsync();
            var existingProjects = await store.LoadAsync(null);
            if (!existingProjects.Any(project =>
                    string.Equals(
                        NormalizeProjectPath(project.ProjectPath),
                        NormalizeProjectPath(fullPath),
                        OperatingSystem.IsWindows()
                            ? StringComparison.OrdinalIgnoreCase
                            : StringComparison.Ordinal)))
            {
                AnsiConsole.MarkupLine("[red]Ce projet n'est pas présent dans l'historique local.[/]");
                return 2;
            }

            await store.RemoveAsync(fullPath);
            AnsiConsole.MarkupLine(
                $"Projet retiré de l'historique local : {Markup.Escape(fullPath)}. Aucun fichier du disque n'a été supprimé.");
            return 0;
        }
        catch (Exception exception) when (IsProjectStoreException(exception))
        {
            AnsiConsole.MarkupLine($"[red]Impossible de retirer le projet : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    private static async Task<int> RunProjectScriptAsync(string? script, string? projectPath, bool dryRun)
    {
        if (string.IsNullOrWhiteSpace(script))
        {
            AnsiConsole.MarkupLine("[red]Le nom du script est obligatoire.[/]");
            return 2;
        }

        try
        {
            var targetDirectory = projectPath ?? Directory.GetCurrentDirectory();
            var command = LocalProjectScriptResolver.Resolve(script, targetDirectory);
            if (dryRun)
            {
                AnsiConsole.MarkupLine($"Simulation du script « {Markup.Escape(command.Script)} » :");
                AnsiConsole.MarkupLine($"  Exécutable : {Markup.Escape(command.ProcessCommand.Executable)}");
                foreach (var argument in command.ProcessCommand.Arguments)
                {
                    AnsiConsole.MarkupLine($"  Argument : {Markup.Escape(argument)}");
                }

                AnsiConsole.MarkupLine($"  Dossier : {Markup.Escape(command.ProjectDirectory)}");
                return 0;
            }

            using var cancellationSource = new CancellationTokenSource();
            ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cancellationSource.Cancel();
            };
            Console.CancelKeyPress += cancelHandler;
            try
            {
                AnsiConsole.MarkupLine($"Exécution du script « {Markup.Escape(script)} » ; Ctrl+C pour annuler.");
                var exitCode = await new LocalProjectScriptRunner().RunAsync(
                    script,
                    command.ProjectDirectory,
                    Console.Out,
                    Console.Error,
                    cancellationSource.Token);
                return exitCode;
            }
            finally
            {
                Console.CancelKeyPress -= cancelHandler;
            }
        }
        catch (OperationCanceledException)
        {
            AnsiConsole.MarkupLine("[yellow]Exécution annulée ; le processus et ses processus enfants ont été arrêtés.[/]");
            return 130;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException
                or InvalidOperationException or Win32Exception or JsonException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible d'exécuter le script : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    private static async Task<IReadOnlyList<RecentProject>> LoadProjectHistoryAsync()
    {
        var store = await InitializeProjectHistoryStoreAsync();
        return await store.LoadAsync(null);
    }

    private static async Task<LocalProjectHistoryStore> InitializeProjectHistoryStoreAsync()
    {
        var preferences = await new LocalPreferencesStore().LoadAsync();
        var store = new LocalProjectHistoryStore();
        await store.LoadAsync(preferences.RecentProjects);
        return store;
    }

    private static string ReadProjectTemplateId(string projectDirectory)
    {
        var manifestPath = Path.Combine(projectDirectory, "frameforge.json");
        if (!File.Exists(manifestPath))
        {
            return "local";
        }

        if ((File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException("Le manifeste frameforge.json ne peut pas être un lien symbolique.");
        }

        using var stream = File.OpenRead(manifestPath);
        if (stream.Length is <= 0 or > 65_536)
        {
            throw new InvalidDataException("Le manifeste frameforge.json est vide ou dépasse la taille maximale.");
        }

        var manifest = JsonSerializer.Deserialize<FrameForgeProjectManifest>(
            stream,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                MaxDepth = 16,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            });
        if (manifest is null
            || manifest.SchemaVersion != 1
            || string.IsNullOrWhiteSpace(manifest.TemplateId)
            || string.IsNullOrWhiteSpace(manifest.RecipeVersion)
            || manifest.Modules is null
            || manifest.Variables is null)
        {
            throw new InvalidDataException("Le manifeste frameforge.json ne respecte pas le schéma pris en charge.");
        }

        return manifest.TemplateId;
    }

    private static bool IsProjectStoreException(Exception exception) =>
        exception is ProjectHistoryException or IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or JsonException;

    private static string NormalizeProjectPath(string projectPath) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectPath));

    private static int WriteShellCompletion(string? shell)
    {
        var script = shell switch
        {
            "bash" => BashCompletion,
            "zsh" => ZshCompletion,
            "fish" => FishCompletion,
            _ => null
        };
        if (script is null)
        {
            AnsiConsole.MarkupLine("[red]Shell non pris en charge. Choisissez bash, zsh ou fish.[/]");
            return 2;
        }

        Console.Write(script);
        return 0;
    }

    private const string BashCompletion = """
        _frameforge_complete() {
          local current="${COMP_WORDS[COMP_CWORD]-}"
          local command="${COMP_WORDS[1]-}"
          local subcommand="${COMP_WORDS[2]-}"
          local suggestions=""
          if (( COMP_CWORD == 1 )); then
            suggestions="catalog describe new doctor template project config deps tools setup services instance ai completion"
          else case "$command" in
            catalog)
              if (( COMP_CWORD <= 2 )); then suggestions="list search show modules"
              else case "$subcommand" in
                list|search|show) suggestions="--json" ;;
                modules)
                  if (( COMP_CWORD == 3 )); then suggestions="list show"
                  else suggestions="--json"; fi ;;
              esac; fi ;;
            template)
              if (( COMP_CWORD <= 2 )); then suggestions="list save export import"
              elif [[ "$subcommand" == "list" ]]; then suggestions="--json"; fi ;;
            project)
              if (( COMP_CWORD <= 2 )); then suggestions="list add remove run"
              elif [[ "$subcommand" == "run" ]]; then suggestions="build test run --project --dry-run"; fi ;;
            config)
              if (( COMP_CWORD <= 2 )); then suggestions="get set"
              elif [[ "$subcommand" == "get" ]]; then suggestions="theme favorite-frameworks --json"
              elif [[ "$subcommand" == "set" ]]; then suggestions="theme favorite-frameworks"; fi ;;
            setup)
              if (( COMP_CWORD <= 2 )); then suggestions="plan install skip unskip reset --json"
              else suggestions="--method --dry-run --allow-network --yes --update-profile --json"; fi ;;
            tools)
              if (( COMP_CWORD <= 2 )); then suggestions="list add update use"
              elif [[ "$subcommand" == "list" ]]; then suggestions="--json"
              elif (( COMP_CWORD == 3 )); then suggestions="fnm uv rustup"
              elif [[ "$subcommand" == "use" ]]; then suggestions="--project --dry-run --yes --expected-sha256"
              else suggestions="--dry-run --allow-network --yes"; fi ;;
            deps|dependencies)
              if (( COMP_CWORD <= 2 )); then suggestions="check update"
              elif [[ "$subcommand" == "check" ]]; then suggestions="--project --package --ecosystem --allow-network --json"
              else suggestions="--project --package --ecosystem --version --dry-run --expected-sha256 --yes --json"; fi ;;
            services)
              if (( COMP_CWORD <= 2 )); then suggestions="list up down logs"
              elif [[ "$subcommand" == "list" ]]; then suggestions="--json"
              elif (( COMP_CWORD == 3 )); then suggestions="mailpit"
              elif [[ "$subcommand" == "up" ]]; then suggestions="--dry-run --allow-network --yes"
              elif [[ "$subcommand" == "down" ]]; then suggestions="--dry-run --yes"
              else suggestions="--dry-run"; fi ;;
            instance)
              if (( COMP_CWORD <= 2 )); then suggestions="login status sync logout recipes"
              elif [[ "$subcommand" == "recipes" ]]; then
                if (( COMP_CWORD == 3 )); then suggestions="plan import generate"
                else suggestions="--version --name --output --dry-run --yes --expect-sha256"; fi
              elif [[ "$subcommand" == "login" ]]; then suggestions="--stdin"
              elif [[ "$subcommand" == "status" ]]; then suggestions="--json --test"
              elif [[ "$subcommand" == "sync" ]]; then suggestions="--json"; fi ;;
            completion) suggestions="bash zsh fish" ;;
            new) suggestions="--template --dir --with --architecture --license --copyright-holder --copyright-year --init-git --package --dev-package --dry-run --allow-network --yes --non-interactive" ;;
            doctor)
              if [[ "$subcommand" == "versions" ]]; then suggestions="--allow-network --json"
              else suggestions="versions --json --fix --dry-run --yes"; fi ;;
          esac; fi
          COMPREPLY=( $(compgen -W "$suggestions" -- "$current") )
        }
        complete -F _frameforge_complete frameforge
        """;

    private const string ZshCompletion = """
        #compdef frameforge
        _frameforge() {
          local -a suggestions
          if (( CURRENT == 2 )); then
            suggestions=(catalog describe new doctor template project config deps tools setup services instance ai completion)
          else
            case $words[2] in
              catalog)
                if (( CURRENT == 3 )); then suggestions=(list search show modules)
                else suggestions=(--json); fi ;;
              template)
                if (( CURRENT == 3 )); then suggestions=(list save export import)
                else suggestions=(--json); fi ;;
              project)
                if (( CURRENT == 3 )); then suggestions=(list add remove run)
                else suggestions=(build test run --project --dry-run); fi ;;
              config)
                if (( CURRENT == 3 )); then suggestions=(get set)
                else suggestions=(theme favorite-frameworks --json); fi ;;
              setup)
                if (( CURRENT == 3 )); then suggestions=(plan install skip unskip reset --json)
                else suggestions=(--method --dry-run --allow-network --yes --update-profile --json); fi ;;
              tools)
                if (( CURRENT == 3 )); then suggestions=(list add update use)
                else suggestions=(fnm uv rustup --json --project --dry-run --allow-network --yes --expected-sha256); fi ;;
              deps|dependencies)
                if (( CURRENT == 3 )); then suggestions=(check update)
                else suggestions=(--project --package --ecosystem --allow-network --json --version --dry-run --expected-sha256 --yes); fi ;;
              services)
                if (( CURRENT == 3 )); then suggestions=(list up down logs)
                else suggestions=(mailpit --json --dry-run --allow-network --yes); fi ;;
              instance)
                if (( CURRENT == 3 )); then suggestions=(login status sync logout recipes)
                elif [[ $words[3] == recipes ]]; then
                  if (( CURRENT == 4 )); then suggestions=(plan import generate)
                  else suggestions=(--version --name --output --dry-run --yes --expect-sha256); fi
                else suggestions=(--stdin --json --test); fi ;;
              completion) suggestions=(bash zsh fish) ;;
              new) suggestions=(--template --dir --with --architecture --license --copyright-holder --copyright-year --init-git --package --dev-package --dry-run --allow-network --yes --non-interactive) ;;
              doctor)
                if [[ $words[3] == versions ]]; then suggestions=(--allow-network --json)
                else suggestions=(versions --json --fix --dry-run --yes); fi ;;
            esac
          fi
          compadd -- $suggestions
        }
        compdef _frameforge frameforge
        """;

    private const string FishCompletion = """
        complete -c frameforge -f -n "__fish_use_subcommand" -a "catalog describe new doctor template project config deps tools setup services instance ai completion"
        complete -c frameforge -f -n "__fish_seen_subcommand_from catalog" -a "list search show modules"
        complete -c frameforge -f -n "__fish_seen_subcommand_from template" -a "list save export import"
        complete -c frameforge -f -n "__fish_seen_subcommand_from project" -a "list add remove run"
        complete -c frameforge -f -n "__fish_seen_subcommand_from config" -a "get set"
        complete -c frameforge -f -n "__fish_seen_subcommand_from setup" -a "plan install skip unskip reset"
        complete -c frameforge -f -n "__fish_seen_subcommand_from tools" -a "list add update use"
        complete -c frameforge -f -n "__fish_seen_subcommand_from deps dependencies" -a "check update"
        complete -c frameforge -f -n "__fish_seen_subcommand_from services" -a "list up down logs"
        complete -c frameforge -f -n "__fish_seen_subcommand_from instance" -a "login status sync logout recipes"
        complete -c frameforge -f -n "__fish_seen_subcommand_from instance; and __fish_seen_subcommand_from recipes" -a "plan import generate"
        complete -c frameforge -f -n "__fish_seen_subcommand_from doctor" -a "versions"
        complete -c frameforge -n "__fish_seen_subcommand_from doctor; and __fish_seen_subcommand_from versions" -l allow-network
        complete -c frameforge -f -n "__fish_seen_subcommand_from completion" -a "bash zsh fish"
        complete -c frameforge -f -n "__fish_seen_subcommand_from run" -a "build test run"
        complete -c frameforge -l json
        complete -c frameforge -l dry-run
        complete -c frameforge -l non-interactive
        """;

    private static async Task<int> DisplayConfigurationAsync(string? key, bool asJson)
    {
        try
        {
            var preferences = await new LocalPreferencesStore().LoadAsync();
            if (key is null)
            {
                if (asJson)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        preferences.Theme,
                        FavoriteFrameworkIds = preferences.FavoriteFrameworkIds
                    }, JsonOptions));
                    return 0;
                }

                var table = new Table().AddColumn("Clé").AddColumn("Valeur");
                table.AddRow("theme", Markup.Escape(preferences.Theme));
                table.AddRow(
                    "favorite-frameworks",
                    Markup.Escape(preferences.FavoriteFrameworkIds.Count == 0
                        ? "Aucun favori"
                        : string.Join(", ", preferences.FavoriteFrameworkIds)));
                AnsiConsole.Write(table);
                return 0;
            }

            object value = key switch
            {
                "theme" => preferences.Theme,
                "favorite-frameworks" => preferences.FavoriteFrameworkIds,
                _ => throw new ArgumentException(
                    "Clé inconnue. Les clés disponibles sont : theme et favorite-frameworks.",
                    nameof(key))
            };
            if (asJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { Key = key, Value = value }, JsonOptions));
            }
            else
            {
                var displayValue = value is IReadOnlyList<string> favoriteIds
                    ? favoriteIds.Count == 0 ? "Aucun favori" : string.Join(", ", favoriteIds)
                    : value.ToString() ?? string.Empty;
                AnsiConsole.MarkupLine($"{Markup.Escape(key)} : {Markup.Escape(displayValue)}");
            }

            return 0;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible de lire la configuration : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    private static async Task<int> SetConfigurationAsync(string? key, string? value)
    {
        if (string.IsNullOrWhiteSpace(key) || value is null)
        {
            AnsiConsole.MarkupLine("[red]La clé et la valeur de configuration sont obligatoires.[/]");
            return 2;
        }

        if (!LocalConfigurationService.IsSupportedKey(key))
        {
            AnsiConsole.MarkupLine("[red]Clé inconnue. Les clés disponibles sont : theme et favorite-frameworks.[/]");
            return 2;
        }

        try
        {
            var preferencesStore = new LocalPreferencesStore();
            var preferences = await preferencesStore.LoadAsync();
            LocalPreferences updatedPreferences;
            if (key == "theme")
            {
                updatedPreferences = LocalConfigurationService.SetTheme(preferences, value);
            }
            else
            {
                var catalog = LoadCatalog();
                if (catalog is null)
                {
                    return 1;
                }

                updatedPreferences = LocalConfigurationService.SetFavoriteFrameworks(preferences, value, catalog);
            }

            await preferencesStore.SaveAsync(updatedPreferences);
            AnsiConsole.MarkupLine($"Préférence enregistrée : {Markup.Escape(key)}.");
            return 0;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible d'enregistrer la configuration : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }
    }

    /// <summary>Journal d'activité local : type d'événement et date uniquement, jamais d'erreur bloquante.</summary>
    private static async Task RecordActivityAsync(Guid operationId, ActivityEventKind kind)
    {
        try
        {
            await new LocalActivityStore().RecordAsync(
                new ActivityEvent(operationId, kind, DateTimeOffset.UtcNow), CancellationToken.None);
        }
        catch (Exception exception) when (
            exception is ActivityStoreException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AnsiConsole.MarkupLine(
                $"[yellow]Le journal d'activité local n'a pas été mis à jour : {Markup.Escape(exception.Message)}[/]");
        }
    }

    private static async Task RecordGeneratedProjectAsync(
        string projectName,
        string templateId,
        string projectPath)
    {
        try
        {
            var store = await InitializeProjectHistoryStoreAsync();
            await store.RecordAsync(new RecentProject(
                projectName,
                templateId,
                projectPath,
                DateTimeOffset.UtcNow));
        }
        catch (Exception exception) when (IsProjectStoreException(exception))
        {
            AnsiConsole.MarkupLine(
                $"[yellow]Le projet a été créé, mais l'historique local n'a pas été mis à jour : {Markup.Escape(exception.Message)}[/]");
        }
    }

    private static async Task<int> RunDoctorAsync(bool asJson, bool fix, bool dryRun, bool yes)
    {
        if ((dryRun || yes) && !fix)
        {
            AnsiConsole.MarkupLine("[red]Les options --dry-run et --yes nécessitent --fix.[/]");
            return 2;
        }

        var doctor = new LocalEnvironmentDoctor();
        var diagnostic = await doctor.CheckAsync();
        LocalEnvironmentFixPlan? fixPlan = null;
        IReadOnlyList<LocalEnvironmentFixResult> fixResults = [];
        var confirmationRequired = false;
        if (fix)
        {
            fixPlan = doctor.CreateFixPlan(diagnostic);
            confirmationRequired = !dryRun && !yes && fixPlan.Fixes.Count > 0;
            if (!dryRun && yes && fixPlan.Fixes.Count > 0)
            {
                if (!asJson)
                {
                    AnsiConsole.MarkupLine(
                        "[yellow]Corrections confirmées par --yes ; les actions réseau seront exécutées.[/]");
                }

                fixResults = await doctor.ApplyFixesAsync(diagnostic);
                diagnostic = await doctor.CheckAsync();
            }
        }

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Checks = diagnostic.Checks,
                diagnostic.HasRequiredTools,
                FixPlan = fixPlan,
                FixResults = fixResults,
                ConfirmationRequired = confirmationRequired,
                DryRun = dryRun
            }, JsonOptions));
        }
        else
        {
            if (fixPlan is not null)
            {
                AnsiConsole.MarkupLine(
                    dryRun
                        ? "[bold]Corrections prévues (simulation, aucun changement appliqué) :[/]"
                        : "[bold]Plan de correction :[/]");
                foreach (var correction in fixPlan.Fixes)
                {
                    var command = string.Join(" ", new[] { correction.Executable }.Concat(correction.Arguments));
                    AnsiConsole.MarkupLine(
                        $"  {Markup.Escape(correction.Name)} — {Markup.Escape(correction.Details)}");
                    AnsiConsole.MarkupLine($"    Commande : {Markup.Escape(command)}");
                    if (correction.RequiresNetwork)
                    {
                        AnsiConsole.MarkupLine("    Accès réseau requis.");
                    }
                }

                foreach (var action in fixPlan.ManualActions)
                {
                    AnsiConsole.MarkupLine($"  Action manuelle : {Markup.Escape(action)}");
                }

                if (fixPlan.Fixes.Count == 0 && fixPlan.ManualActions.Count == 0)
                {
                    AnsiConsole.MarkupLine("  Aucune correction n'est nécessaire.");
                }

                if (confirmationRequired)
                {
                    AnsiConsole.MarkupLine(
                        "[yellow]Aucune correction exécutée. Relancez avec --fix --yes pour confirmer.[/]");
                }

                foreach (var result in fixResults)
                {
                    AnsiConsole.MarkupLine(
                        $"{(result.Succeeded ? "[green]Correction réussie[/]" : "[red]Échec de correction[/]")} " +
                        $"{Markup.Escape(result.Name)} : {Markup.Escape(result.Details)}");
                }
            }

            var table = new Table()
                .AddColumn("Vérification")
                .AddColumn("Recette")
                .AddColumn("État")
                .AddColumn("Détail");

            foreach (var check in diagnostic.Checks)
            {
                var state = check.Available
                    ? "[green]Disponible[/]"
                    : check.Required
                        ? "[red]Manquant[/]"
                        : "[yellow]Optionnel / absent[/]";
                table.AddRow(
                    Markup.Escape(check.Name),
                    Markup.Escape(check.Scope),
                    state,
                    Markup.Escape(check.Details));
            }

            AnsiConsole.Write(table);
            AnsiConsole.MarkupLine(
                diagnostic.HasRequiredTools
                    ? "[green]Les prérequis indispensables aux recettes .NET sont présents.[/]"
                    : "[red]Des prérequis indispensables manquent. Aucune installation ni modification n'a été effectuée.[/]");
            AnsiConsole.MarkupLine("Node.js et npm sont nécessaires uniquement à la recette React. Ce diagnostic est en lecture seule.");
        }

        return diagnostic.HasRequiredTools ? 0 : 1;
    }

    private static void DisplayFrameworks(IReadOnlyList<FrameworkDefinition> frameworks, bool asJson)
    {
        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(frameworks, JsonOptions));
            return;
        }

        if (frameworks.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]Aucun framework ne correspond à la recherche.[/]");
            return;
        }

        var table = new Table()
            .AddColumn("Identifiant")
            .AddColumn("Framework")
            .AddColumn("Langage")
            .AddColumn("Catégorie")
            .AddColumn("Support");

        foreach (var framework in frameworks)
        {
            table.AddRow(
                Markup.Escape(framework.Id),
                Markup.Escape(framework.Name),
                Markup.Escape(framework.Language),
                Markup.Escape(framework.Category),
                Markup.Escape(FormatSupport(framework.SupportLevel)));
        }

        AnsiConsole.Write(table);
    }

    private static void DisplayModules(IReadOnlyList<ModuleDefinition> modules, bool asJson)
    {
        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(modules, JsonOptions));
            return;
        }

        if (modules.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]Aucun module n'est disponible.[/]");
            return;
        }

        var table = new Table()
            .AddColumn("Identifiant")
            .AddColumn("Module")
            .AddColumn("Frameworks")
            .AddColumn("Dépendances")
            .AddColumn("Opérations");

        foreach (var module in modules)
        {
            table.AddRow(
                Markup.Escape(module.Id),
                Markup.Escape(module.Name),
                Markup.Escape(string.Join(", ", module.SupportedFrameworkIds)),
                Markup.Escape(module.Dependencies.Count == 0 ? "—" : string.Join(", ", module.Dependencies)),
                module.Operations.Count.ToString());
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine(
            "[grey]Les opérations sont déclaratives ; seules celles prises en charge par le moteur sont appliquées.[/]");
    }

    private static void DisplayModule(ModuleDefinition module)
    {
        AnsiConsole.MarkupLine($"[bold]{Markup.Escape(module.Name)}[/] [grey]({Markup.Escape(module.Id)})[/]");
        AnsiConsole.MarkupLine(Markup.Escape(module.Description));
        AnsiConsole.MarkupLine($"Frameworks : {Markup.Escape(string.Join(", ", module.SupportedFrameworkIds))}");
        AnsiConsole.MarkupLine(
            $"Dépendances : {Markup.Escape(module.Dependencies.Count == 0 ? "—" : string.Join(", ", module.Dependencies))}");
        AnsiConsole.MarkupLine(
            $"Conflits : {Markup.Escape(module.ConflictsWith.Count == 0 ? "—" : string.Join(", ", module.ConflictsWith))}");

        if (module.Operations.Count == 0)
        {
            AnsiConsole.MarkupLine("Opérations : aucune");
        }
        else
        {
            AnsiConsole.MarkupLine("Opérations déclaratives (non exécutées) :");
            foreach (var operation in module.Operations)
            {
                AnsiConsole.MarkupLine(
                    $"  • {Markup.Escape(operation.Kind.ToString())} — {Markup.Escape(operation.Target)} : {Markup.Escape(operation.Value)}");
            }
        }
    }

    private static string FormatSupport(FrameworkSupportLevel supportLevel) => supportLevel switch
    {
        FrameworkSupportLevel.Verified => "Vérifié",
        FrameworkSupportLevel.Experimental => "Expérimental",
        FrameworkSupportLevel.Reference => "Référence",
        _ => throw new ArgumentOutOfRangeException(nameof(supportLevel), supportLevel, null)
    };

    private static string FormatDockerIntent(DockerIntent dockerIntent) => dockerIntent switch
    {
        DockerIntent.NotMentioned => "non mentionné",
        DockerIntent.Requested => "demandé",
        DockerIntent.Excluded => "exclu par la description",
        _ => throw new ArgumentOutOfRangeException(nameof(dockerIntent), dockerIntent, null)
    };

    private static string FormatResourceIntent(ResourceIntent intent) => intent switch
    {
        ResourceIntent.Requested => "demandé",
        ResourceIntent.Excluded => "exclu par la description",
        _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, null)
    };

    private static (string Id, string? Version) ParseTemplateReference(string reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        var separator = reference.LastIndexOf('@');
        if (separator < 0)
        {
            return (reference, null);
        }

        var id = reference[..separator];
        var version = reference[(separator + 1)..];
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version))
        {
            throw new ArgumentException("Le modèle doit être indiqué sous la forme id ou id@version.", nameof(reference));
        }

        return (id, version);
    }

    private static async Task<int> RunGenerationAsync(
        string projectName,
        string templateReference,
        string outputDirectory,
        bool dryRun,
        bool allowNetwork,
        bool yes,
        bool nonInteractive,
        IReadOnlyList<string> moduleIds,
        ProjectGenerationOptions options,
        IReadOnlyList<string> packageReferences,
        IReadOnlyList<string> developmentPackageReferences)
    {
        var catalog = LoadCatalog();
        if (catalog is null)
        {
            return 1;
        }

        string templateId;
        string? requestedVersion;
        try
        {
            (templateId, requestedVersion) = ParseTemplateReference(templateReference);
        }
        catch (ArgumentException exception)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(exception.Message)}[/]");
            return 2;
        }

        ProjectTemplatePreset? localPreset;
        try
        {
            localPreset = new LocalProjectTemplateStore().FindById(templateId);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AnsiConsole.MarkupLine(
                $"[red]Impossible de lire les préréglages locaux : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }

        if (localPreset is not null)
        {
            if (requestedVersion is not null
                && !string.Equals(requestedVersion, localPreset.RecipeVersion, StringComparison.Ordinal))
            {
                AnsiConsole.MarkupLine(
                    $"[red]Version indisponible pour le préréglage « {Markup.Escape(localPreset.Id)} ».[/]");
                return 2;
            }

            templateId = localPreset.RecipeId;
            requestedVersion = localPreset.RecipeVersion;
            moduleIds = localPreset.ModuleIds
                .Concat(moduleIds)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        RecipeDefinition? recipe;
        try
        {
            recipe = RecipeCatalog.LoadEmbedded().FindById(templateId)
                ?? new LocalFrameworkRecipeStore().FindById(templateId);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or JsonException or ArgumentException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible de lire la recette locale : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }

        if (requestedVersion is not null)
        {
            if (recipe is null)
            {
                AnsiConsole.MarkupLine(
                    $"[red]Aucune recette versionnée n'est disponible pour « {Markup.Escape(templateId)} ».[/]");
                return 2;
            }

            if (!string.Equals(recipe.Version, requestedVersion, StringComparison.Ordinal))
            {
                AnsiConsole.MarkupLine(
                    $"[red]Version indisponible pour « {Markup.Escape(templateId)} » : demandée {Markup.Escape(requestedVersion)}, disponible {Markup.Escape(recipe.Version)}.[/]");
                return 2;
            }
        }

        var framework = catalog.FindById(templateId);
        if (framework is null)
        {
            AnsiConsole.MarkupLine($"[red]Modèle inconnu : {Markup.Escape(templateId)}[/]");
            return 2;
        }

        ProjectGenerationPlan plan;
        try
        {
            recipe ??= RecipeCatalog.LoadEmbedded().FindById(templateId)
                ?? throw new NotSupportedException($"La recette « {templateId} » n'est pas disponible.");
            if (packageReferences.Count + developmentPackageReferences.Count > 0)
            {
                options = options with
                {
                    Packages = await ResolveUserPackagesAsync(
                        recipe, packageReferences, developmentPackageReferences, allowNetwork)
                };
            }

            plan = ProjectGenerationPlanner.CreatePlan(recipe, projectName, outputDirectory,
                requestedModuleIds: moduleIds, options: options);
            var toolChecks = await RecipeToolAvailabilityProbe.CheckAsync(plan.Tools);
            plan = plan.WithToolChecks(toolChecks);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            AnsiConsole.MarkupLine($"[red]Impossible de préparer le projet : {Markup.Escape(exception.Message)}[/]");
            return 2;
        }

        if (!Directory.Exists(outputDirectory))
        {
            AnsiConsole.MarkupLine($"[red]Le dossier de sortie n'existe pas : {Markup.Escape(Path.GetFullPath(outputDirectory))}[/]");
            return 2;
        }

        if (Directory.Exists(plan.TargetPath) || File.Exists(plan.TargetPath))
        {
            AnsiConsole.MarkupLine($"[red]La destination existe déjà : {Markup.Escape(plan.TargetPath)}[/]");
            return 2;
        }

        DisplayPlan(plan, framework.SupportLevel);
        AnsiConsole.MarkupLine("[bold]Commandes prévues :[/]");
        foreach (var command in plan.Commands)
        {
            AnsiConsole.MarkupLine($"  {Markup.Escape(command.Executable)} — {Markup.Escape(command.Purpose)}");
            foreach (var argument in command.Arguments)
            {
                AnsiConsole.MarkupLine($"    {Markup.Escape(argument)}");
            }

            if (command.RequiresNetwork)
            {
                AnsiConsole.MarkupLine("    Accès réseau requis.");
            }
        }

        AnsiConsole.MarkupLine("[bold]Fichiers créés ou modifiés :[/]");
        foreach (var file in plan.Files)
        {
            AnsiConsole.MarkupLine(
                $"  {ProjectPlanLabels.FileAction(file.Action)} : {Markup.Escape(file.Path)} — {Markup.Escape(file.Purpose)}");
        }

        AnsiConsole.MarkupLine("[bold]Outils requis :[/]");
        foreach (var tool in plan.Tools)
        {
            AnsiConsole.MarkupLine(
                $"  {ProjectPlanLabels.Tool(tool.Tool)} : {ProjectPlanLabels.ToolStatus(tool.Status)} — {Markup.Escape(tool.Details ?? "Disponibilité non vérifiée.")}");
        }

        AnsiConsole.MarkupLine("[bold]Paquets :[/]");
        foreach (var package in plan.Packages)
        {
            var manager = package.Manager is { } packageManager
                ? ProjectPlanLabels.PackageManager(packageManager)
                : "gestionnaire non déclaré";
            AnsiConsole.MarkupLine(
                $"  {Markup.Escape(package.PackageId)}@{Markup.Escape(package.Version)} ({Markup.Escape(manager)}) — {Markup.Escape(package.Source)}");
        }

        AnsiConsole.MarkupLine("[bold]Variables déclarées :[/]");
        foreach (var variable in plan.Variables)
        {
            var definition = variable.Definition;
            var requirement = definition.Required ? "obligatoire" : "facultative";
            var visibility = definition.Secret ? "secrète" : "non secrète";
            var value = definition.Secret
                ? "valeur secrète masquée"
                : variable.IsProvided
                    ? $"valeur : {variable.Value}"
                    : "valeur non fournie";
            AnsiConsole.MarkupLine(
                $"  {Markup.Escape(definition.Id)} — {Markup.Escape(definition.Description)}; {requirement}, {visibility}; {Markup.Escape(value)}");
        }

        AnsiConsole.MarkupLine("[bold]Accès réseau :[/]");
        foreach (var access in plan.NetworkAccesses)
        {
            AnsiConsole.MarkupLine($"  {Markup.Escape(access)}");
        }

        AnsiConsole.MarkupLine("[bold]Risques et limites :[/]");
        foreach (var risk in plan.Risks)
        {
            AnsiConsole.MarkupLine($"  {Markup.Escape(risk.Message)}");
        }

        if (plan.BlockingIssues.Count > 0)
        {
            AnsiConsole.MarkupLine("[red]Le plan est bloqué :[/]");
            foreach (var blocker in plan.BlockingIssues)
            {
                AnsiConsole.MarkupLine($"  {Markup.Escape(blocker.Message)}");
            }

            return 2;
        }

        if (dryRun)
        {
            AnsiConsole.MarkupLine("Simulation terminée ; aucun fichier n'a été créé.");
            return 0;
        }

        if (plan.RequiresNetwork && !allowNetwork)
        {
            AnsiConsole.MarkupLine("[red]Le plan exige un accès réseau. Relancez avec --allow-network après avoir vérifié les commandes prévues.[/]");
            return 2;
        }

        if (!yes)
        {
            if (nonInteractive || Console.IsInputRedirected || Console.IsOutputRedirected)
            {
                AnsiConsole.MarkupLine("[red]L'exécution non interactive exige --yes après l'affichage du plan.[/]");
                return 2;
            }

            if (!AnsiConsole.Confirm($"Créer le projet dans « {plan.TargetPath} » ?"))
            {
                AnsiConsole.MarkupLine("Création annulée.");
                return 3;
            }
        }

        using var cancellationSource = new CancellationTokenSource();
        var operationId = Guid.NewGuid();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellationSource.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;

        try
        {
            AnsiConsole.MarkupLine("[yellow]Génération en cours ; les paquets ne sont pas restaurés automatiquement.[/]");
            var generator = new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"));
            await RecordActivityAsync(operationId, ActivityEventKind.Started);
            var result = await generator.GenerateAsync(plan, allowNetwork, cancellationSource.Token);
            await RecordActivityAsync(operationId, ActivityEventKind.Completed);

            if (!string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                Console.WriteLine(result.StandardOutput.TrimEnd());
            }

            AnsiConsole.MarkupLine($"[green]Projet créé : {Markup.Escape(result.ProjectPath)}[/]");
            AnsiConsole.MarkupLine(plan.Recipe.Generator switch
            {
                DotnetTemplateGenerator => "Les dépendances du projet ne sont pas téléchargées automatiquement ; utilisez dotnet restore.",
                CreateViteGenerator => "Les dépendances du projet ne sont pas téléchargées automatiquement ; utilisez npm install.",
                _ => "Consultez les instructions du projet pour installer ses prérequis et le démarrer ; aucune dépendance n’a été installée."
            });
            await RecordGeneratedProjectAsync(projectName, plan.TemplateId, result.ProjectPath);
            return 0;
        }
        catch (OperationCanceledException)
        {
            await RecordActivityAsync(operationId, ActivityEventKind.Cancelled);
            AnsiConsole.MarkupLine("[yellow]Génération annulée ; les fichiers temporaires ont été nettoyés.[/]");
            return 130;
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or TimeoutException
                or Win32Exception
                or JsonException
                or InvalidOperationException
                or ProjectGenerationException)
        {
            await RecordActivityAsync(operationId, ActivityEventKind.Failed);
            AnsiConsole.MarkupLine($"[red]Échec de la génération : {Markup.Escape(exception.Message)}[/]");
            if (exception is ProjectGenerationException generationException)
            {
                if (!string.IsNullOrWhiteSpace(generationException.StandardOutput))
                {
                    Console.Error.WriteLine(generationException.StandardOutput);
                }

                if (!string.IsNullOrWhiteSpace(generationException.StandardError))
                {
                    Console.Error.WriteLine(generationException.StandardError);
                }
            }

            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }

    private static async Task<IReadOnlyList<UserPackageRequest>> ResolveUserPackagesAsync(
        RecipeDefinition recipe,
        IReadOnlyList<string> packageReferences,
        IReadOnlyList<string> developmentPackageReferences,
        bool allowNetwork)
    {
        var ecosystem = UserPackagePolicy.GetEcosystem(recipe)
            ?? throw new ArgumentException(UserPackagePolicy.UnsupportedMessage(recipe));
        if (developmentPackageReferences.Count > 0 && ecosystem != PackageEcosystem.Npm)
        {
            throw new ArgumentException("--dev-package ne concerne que les recettes npm ; NuGet n'a pas de dépendance de développement.");
        }

        var requests = new List<UserPackageRequest>();
        UserPackageVersionResolver? resolver = null;
        foreach (var (reference, isDevelopment) in packageReferences.Select(item => (item, false))
            .Concat(developmentPackageReferences.Select(item => (item, true))))
        {
            var (id, version) = UserPackagePolicy.ParseReference(reference, ecosystem);
            var nameError = UserPackagePolicy.ValidateName(ecosystem, id);
            if (nameError is not null)
            {
                throw new ArgumentException($"Paquet « {reference} » : {nameError}");
            }

            if (string.IsNullOrEmpty(version))
            {
                if (!allowNetwork)
                {
                    throw new ArgumentException(
                        $"Paquet « {id} » : indiquez une version exacte (id@1.2.3) ou ajoutez --allow-network pour résoudre la dernière version stable auprès du registre officiel.");
                }

                resolver ??= new UserPackageVersionResolver(new PackageRegistryClient());
                try
                {
                    version = await resolver.ResolveLatestStableAsync(ecosystem, id);
                }
                catch (InvalidOperationException exception)
                {
                    throw new ArgumentException($"Paquet « {id} » : {exception.Message}");
                }

                AnsiConsole.MarkupLine(
                    $"Version résolue auprès du registre officiel : {Markup.Escape(id)}@{Markup.Escape(version)}");
            }

            requests.Add(new UserPackageRequest(id, version, isDevelopment));
        }

        return requests;
    }

    private static void DisplayPlan(ProjectGenerationPlan plan, FrameworkSupportLevel supportLevel)
    {
        AnsiConsole.Write(new Rule("Plan de génération"));
        AnsiConsole.MarkupLine(
            $"Modèle : [bold]{Markup.Escape(plan.TemplateId)}[/] ({Markup.Escape(FormatSupport(supportLevel))})");
        AnsiConsole.MarkupLine($"Destination : {Markup.Escape(plan.TargetPath)}");
        AnsiConsole.MarkupLine($"Architecture : {Markup.Escape(plan.Options.Architecture ?? "non déclarée")}");
        AnsiConsole.MarkupLine($"Licence : {Markup.Escape(plan.Options.License ?? "aucune")}");
        if (plan.Options.License is not null)
        {
            AnsiConsole.MarkupLine($"Copyright : {Markup.Escape(plan.Options.CopyrightYear!)} {Markup.Escape(plan.Options.CopyrightHolder!)}");
        }
        AnsiConsole.MarkupLine($"Initialisation Git : {(plan.Options.InitializeGit ? "oui" : "non")}");
        AnsiConsole.MarkupLine(
            plan.RequiresNetwork
                ? "Ce plan demande un accès réseau déclaré ; consultez l'inventaire ci-dessous."
                : "Ce plan n'accède pas au réseau ; les dépendances du projet ne seront pas restaurées.");
        AnsiConsole.MarkupLine("Aucune commande shell n'est utilisée.");

        var commandTable = new Table()
            .AddColumn("Élément")
            .AddColumn("Valeur");
        commandTable.AddRow("Exécutable", Markup.Escape(plan.Executable));

        for (var index = 0; index < plan.Arguments.Count; index++)
        {
            commandTable.AddRow($"Argument {index + 1}", Markup.Escape(plan.Arguments[index]));
        }

        AnsiConsole.Write(commandTable);

        foreach (var module in plan.Modules)
        {
            AnsiConsole.MarkupLine(
                $"Module : {Markup.Escape(module.Definition.Name)} — {Markup.Escape(module.Explanation)}");
        }

        foreach (var issue in plan.ModuleIssues)
        {
            AnsiConsole.MarkupLine($"[red]Problème de module : {Markup.Escape(issue.Message)}[/]");
        }

    }

}
