using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using FrameForge.Core;
using Spectre.Console;

namespace FrameForge.Cli;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<FrameworkSupportLevel>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<DockerIntent>(JsonNamingPolicy.CamelCase)
        }
    };

    public static Task<int> Main(string[] args)
    {
        var rootCommand = new RootCommand("FrameForge — boîte à outils locale pour projets de développement.");
        var catalogCommand = new Command("catalog", "Consulter le catalogue local de frameworks.");
        var describeCommand = new Command("describe", "Analyser localement une description de projet.");
        var listCommand = new Command("list", "Afficher les frameworks disponibles.");
        var searchCommand = new Command("search", "Rechercher dans les fiches du catalogue.");
        var showCommand = new Command("show", "Afficher une fiche du catalogue.");
        var queryArgument = new Argument<string>("query");
        var idArgument = new Argument<string>("id");
        var descriptionArgument = new Argument<string>("description");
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
        var describeJsonOption = new Option<bool>("--json")
        {
            Description = "Afficher l'analyse au format JSON."
        };

        listCommand.Options.Add(listJsonOption);
        searchCommand.Arguments.Add(queryArgument);
        searchCommand.Options.Add(searchJsonOption);
        showCommand.Arguments.Add(idArgument);
        showCommand.Options.Add(showJsonOption);
        describeCommand.Arguments.Add(descriptionArgument);
        describeCommand.Options.Add(describeJsonOption);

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

            var analysis = ProjectDescriptionAnalyzer.Analyze(description);
            var recommendations = new List<(FrameworkDefinition Framework, string Reason)>();
            foreach (var recommendation in analysis.Recommendations)
            {
                var framework = catalog.FindById(recommendation.FrameworkId);
                if (framework is not null)
                {
                    recommendations.Add((framework, recommendation.Reason));
                }
            }

            if (parseResult.GetValue(describeJsonOption))
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    Recommendations = recommendations.Select(recommendation => new
                    {
                        recommendation.Framework,
                        recommendation.Reason
                    }),
                    analysis.DockerIntent
                }, JsonOptions));
                return 0;
            }

            if (recommendations.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]Aucun framework du catalogue ne correspond aux mots-clés reconnus.[/]");
            }
            else
            {
                foreach (var recommendation in recommendations)
                {
                    AnsiConsole.MarkupLine(
                        $"[bold]{Markup.Escape(recommendation.Framework.Name)}[/] — {Markup.Escape(recommendation.Reason)} " +
                        $"[grey]({Markup.Escape(FormatSupport(recommendation.Framework.SupportLevel))})[/]");
                }
            }

            AnsiConsole.MarkupLine($"Docker : {Markup.Escape(FormatDockerIntent(analysis.DockerIntent))}");
            AnsiConsole.MarkupLine("Analyse locale par mots-clés ; les recommandations ne génèrent aucun projet.");
            return 0;
        });

        catalogCommand.Subcommands.Add(listCommand);
        catalogCommand.Subcommands.Add(searchCommand);
        catalogCommand.Subcommands.Add(showCommand);
        rootCommand.Subcommands.Add(catalogCommand);
        rootCommand.Subcommands.Add(describeCommand);

        rootCommand.SetAction(_ =>
            AnsiConsole.MarkupLine("FrameForge — commandes disponibles : [bold]catalog[/] et [bold]describe[/]."));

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
}
