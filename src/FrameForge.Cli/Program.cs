using System.CommandLine;
using Spectre.Console;

var rootCommand = new RootCommand("FrameForge — boîte à outils locale pour projets de développement.");

rootCommand.SetAction(_ =>
    AnsiConsole.MarkupLine("FrameForge — aucune commande métier n'est encore disponible dans cette version."));

return await rootCommand.Parse(args).InvokeAsync();
