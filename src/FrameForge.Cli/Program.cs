using System.CommandLine;
using System.ComponentModel;
using System.Diagnostics;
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
        var listCommand = new Command("list", "Afficher les frameworks disponibles.");
        var searchCommand = new Command("search", "Rechercher dans les fiches du catalogue.");
        var showCommand = new Command("show", "Afficher une fiche du catalogue.");
        var modulesCommand = new Command("modules", "Consulter les modules déclaratifs disponibles.");
        var modulesListCommand = new Command("list", "Afficher les modules disponibles.");
        var modulesShowCommand = new Command("show", "Afficher un module et ses opérations déclaratives.");
        var queryArgument = new Argument<string>("query");
        var idArgument = new Argument<string>("id");
        var moduleIdArgument = new Argument<string>("id");
        var descriptionArgument = new Argument<string>("description");
        var projectNameArgument = new Argument<string>("name");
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
        var modulesOption = new Option<string?>("--with")
        {
            Description = "Identifiants des modules à inclure, séparés par des virgules."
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

        listCommand.Options.Add(listJsonOption);
        searchCommand.Arguments.Add(queryArgument);
        searchCommand.Options.Add(searchJsonOption);
        showCommand.Arguments.Add(idArgument);
        showCommand.Options.Add(showJsonOption);
        modulesListCommand.Options.Add(modulesListJsonOption);
        modulesShowCommand.Arguments.Add(moduleIdArgument);
        modulesShowCommand.Options.Add(modulesShowJsonOption);
        describeCommand.Arguments.Add(descriptionArgument);
        describeCommand.Options.Add(describeJsonOption);
        newCommand.Arguments.Add(projectNameArgument);
        newCommand.Options.Add(templateOption);
        newCommand.Options.Add(directoryOption);
        newCommand.Options.Add(dryRunOption);
        newCommand.Options.Add(allowNetworkOption);
        newCommand.Options.Add(yesOption);
        newCommand.Options.Add(modulesOption);
        doctorCommand.Options.Add(doctorJsonOption);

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

        describeCommand.SetAction(parseResult =>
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

            if (parseResult.GetValue(describeJsonOption))
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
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
                moduleIds);
        });

        doctorCommand.SetAction(parseResult =>
            RunDoctorAsync(parseResult.GetValue(doctorJsonOption)));

        catalogCommand.Subcommands.Add(listCommand);
        catalogCommand.Subcommands.Add(searchCommand);
        catalogCommand.Subcommands.Add(showCommand);
        modulesCommand.Subcommands.Add(modulesListCommand);
        modulesCommand.Subcommands.Add(modulesShowCommand);
        catalogCommand.Subcommands.Add(modulesCommand);
        rootCommand.Subcommands.Add(catalogCommand);
        rootCommand.Subcommands.Add(describeCommand);
        rootCommand.Subcommands.Add(newCommand);
        rootCommand.Subcommands.Add(doctorCommand);

        rootCommand.SetAction(_ =>
            AnsiConsole.MarkupLine("FrameForge — commandes disponibles : [bold]catalog[/], [bold]describe[/], [bold]new[/] et [bold]doctor[/]."));

        return rootCommand.Parse(args).InvokeAsync();
    }

    private static FrameworkCatalog? LoadCatalog()
    {
        var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json");
        try
        {
            using var stream = File.OpenRead(catalogPath);
            return FrameworkCatalog.Load(stream);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException)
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

    private static async Task<int> RunDoctorAsync(bool asJson)
    {
        var checks = new List<DoctorCheck>();
        var dotnet = await RunDiagnosticCommandAsync("dotnet", "--list-sdks");
        var sdkVersions = dotnet.StandardOutput
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
            .Where(versionText => Version.TryParse(versionText, out var version) && version.Major == 10)
            .ToArray();
        var hasDotnet10 = dotnet.ExitCode == 0 && sdkVersions.Length > 0;
        checks.Add(new DoctorCheck(
            ".NET SDK 10",
            "Recettes ASP.NET Core et Avalonia",
            hasDotnet10,
            true,
            hasDotnet10
                ? $"Disponible : {string.Join(", ", sdkVersions)}"
                : dotnet.GetFailureDetails("Aucun SDK .NET 10 détecté.")));

        if (dotnet.Started && dotnet.ExitCode == 0)
        {
            var avaloniaTemplates = await RunDiagnosticCommandAsync("dotnet", "new", "list", "avalonia");
            var hasAvaloniaTemplate = avaloniaTemplates.ExitCode == 0
                && avaloniaTemplates.StandardOutput.Contains("avalonia.app", StringComparison.OrdinalIgnoreCase);
            checks.Add(new DoctorCheck(
                "Modèle Avalonia",
                "Recette Avalonia",
                hasAvaloniaTemplate,
                true,
                hasAvaloniaTemplate
                    ? "Le modèle avalonia.app est installé."
                    : avaloniaTemplates.GetFailureDetails("Le modèle avalonia.app n'est pas installé.")));
        }
        else
        {
            checks.Add(new DoctorCheck(
                "Modèle Avalonia",
                "Recette Avalonia",
                false,
                true,
                "Impossible à vérifier sans le SDK .NET."));
        }

        var node = await RunDiagnosticCommandAsync("node", "--version");
        checks.Add(new DoctorCheck(
            "Node.js",
            "Recette React",
            node.ExitCode == 0,
            false,
            node.ExitCode == 0 ? node.StandardOutput.Trim() : node.GetFailureDetails("Node.js est introuvable.")));

        var npm = await RunDiagnosticCommandAsync("npm", "--version");
        checks.Add(new DoctorCheck(
            "npm",
            "Recette React",
            npm.ExitCode == 0,
            false,
            npm.ExitCode == 0 ? npm.StandardOutput.Trim() : npm.GetFailureDetails("npm est introuvable.")));

        var hasRequiredTools = checks.All(check => !check.Required || check.Available);
        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Checks = checks,
                HasRequiredTools = hasRequiredTools
            }, JsonOptions));
        }
        else
        {
            var table = new Table()
                .AddColumn("Vérification")
                .AddColumn("Recette")
                .AddColumn("État")
                .AddColumn("Détail");

            foreach (var check in checks)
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
                hasRequiredTools
                    ? "[green]Les prérequis indispensables aux recettes .NET sont présents.[/]"
                    : "[red]Des prérequis indispensables manquent. Aucune installation ni modification n'a été effectuée.[/]");
            AnsiConsole.MarkupLine("Node.js et npm sont nécessaires uniquement à la recette React. Ce diagnostic est en lecture seule.");
        }

        return hasRequiredTools ? 0 : 1;
    }

    private static async Task<DiagnosticCommandResult> RunDiagnosticCommandAsync(
        string executable,
        params string[] arguments)
    {
        ProcessCommand command;
        try
        {
            command = ProcessCommandResolver.Resolve(executable, arguments);
        }
        catch (FileNotFoundException exception)
        {
            return new DiagnosticCommandResult(false, null, string.Empty, string.Empty, exception.Message);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = command.Executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new DiagnosticCommandResult(false, null, string.Empty, string.Empty, $"Impossible de démarrer {executable}.");
            }
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            return new DiagnosticCommandResult(false, null, string.Empty, string.Empty, $"{executable} est introuvable.");
        }

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        using var timeoutSource = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(outputTask, errorTask);
            return new DiagnosticCommandResult(false, null, outputTask.Result, errorTask.Result, $"{executable} a dépassé le délai de 10 secondes.");
        }

        return new DiagnosticCommandResult(
            true,
            process.ExitCode,
            await outputTask,
            await errorTask,
            string.Empty);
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

    private static async Task<int> RunGenerationAsync(
        string projectName,
        string templateReference,
        string outputDirectory,
        bool dryRun,
        bool allowNetwork,
        bool yes,
        IReadOnlyList<string> moduleIds)
    {
        var catalog = LoadCatalog();
        if (catalog is null)
        {
            return 1;
        }

        var versionSeparator = templateReference.LastIndexOf('@');
        var templateId = versionSeparator < 0
            ? templateReference
            : templateReference[..versionSeparator];
        var requestedVersion = versionSeparator < 0
            ? null
            : templateReference[(versionSeparator + 1)..];
        if (string.IsNullOrWhiteSpace(templateId)
            || requestedVersion is not null && string.IsNullOrWhiteSpace(requestedVersion))
        {
            AnsiConsole.MarkupLine("[red]Le modèle doit être indiqué sous la forme id ou id@version.[/]");
            return 2;
        }

        if (requestedVersion is not null)
        {
            var recipe = RecipeCatalog.LoadEmbedded().FindById(templateId);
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
            plan = ProjectGenerationPlanner.CreatePlan(templateId, projectName, outputDirectory, moduleIds);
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
            AnsiConsole.MarkupLine("[red]Ce modèle télécharge create-vite depuis npm. Relancez avec --allow-network après avoir vérifié le plan.[/]");
            return 2;
        }

        if (!yes)
        {
            if (Console.IsInputRedirected || Console.IsOutputRedirected)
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
            var result = await generator.GenerateAsync(plan, allowNetwork, cancellationSource.Token);

            if (!string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                Console.WriteLine(result.StandardOutput.TrimEnd());
            }

            AnsiConsole.MarkupLine($"[green]Projet créé : {Markup.Escape(result.ProjectPath)}[/]");
            AnsiConsole.MarkupLine("Les dépendances du projet ne sont pas téléchargées automatiquement ; utilisez dotnet restore ou npm install.");
            return 0;
        }
        catch (OperationCanceledException)
        {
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

    private static void DisplayPlan(ProjectGenerationPlan plan, FrameworkSupportLevel supportLevel)
    {
        AnsiConsole.Write(new Rule("Plan de génération"));
        AnsiConsole.MarkupLine(
            $"Modèle : [bold]{Markup.Escape(plan.TemplateId)}[/] ({Markup.Escape(FormatSupport(supportLevel))})");
        AnsiConsole.MarkupLine($"Destination : {Markup.Escape(plan.TargetPath)}");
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

    private sealed record DoctorCheck(
        string Name,
        string Scope,
        bool Available,
        bool Required,
        string Details);

    private sealed record DiagnosticCommandResult(
        bool Started,
        int? ExitCode,
        string StandardOutput,
        string StandardError,
        string FailureDetails)
    {
        public string GetFailureDetails(string fallback)
        {
            if (!string.IsNullOrWhiteSpace(FailureDetails))
            {
                return FailureDetails;
            }

            if (!string.IsNullOrWhiteSpace(StandardError))
            {
                return StandardError.Trim();
            }

            if (!string.IsNullOrWhiteSpace(StandardOutput))
            {
                return StandardOutput.Trim();
            }

            return fallback;
        }
    }
}
