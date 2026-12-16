using System.CommandLine;
using System.Text.Json;
using FrameForge.Infrastructure;

namespace FrameForge.Cli;

public static class RemoteRecipeCommands
{
    public static Command Create(RemoteRecipeService? service = null, Func<string, bool>? confirmer = null)
    {
        // Lazy construction: even --help must not initialize a native secret store.
        confirmer ??= Confirm;
        var root = new Command("recipes", "Examiner, épingler et générer des recettes inline du cache de l’instance configurée.");
        foreach (var operation in new[] { "plan", "import", "generate" })
        {
            var command = new Command(operation, operation switch
            {
                "plan" => "Afficher le plan complet avant import, sans écriture de recette.",
                "import" => "Importer une version exacte en épingle locale immuable.",
                _ => "Générer depuis une épingle explicite après revérification de la provenance."
            });
            var id = new Argument<string>(operation == "generate" ? "pin" : "id");
            var version = new Option<string>("--version") { Required = operation != "generate", Description = "Version exacte du document en cache." };
            var name = new Option<string>("--name") { Required = true, Description = "Nom du projet réellement planifié." };
            var output = new Option<string>("--output") { DefaultValueFactory = _ => ".", Description = "Dossier parent existant du projet." };
            var dryRun = new Option<bool>("--dry-run") { Description = "Afficher uniquement le plan et ses empreintes." };
            var yes = new Option<bool>("--yes") { Description = "Confirmation non interactive ; exige --expect-sha256." };
            var expected = new Option<string>("--expect-sha256") { Description = "SHA-256 de confirmation du plan précédemment examiné." };
            command.Arguments.Add(id);
            if (operation != "generate") command.Options.Add(version);
            command.Options.Add(name);
            command.Options.Add(output);
            if (operation != "plan")
            {
                command.Options.Add(dryRun);
                command.Options.Add(yes);
                command.Options.Add(expected);
            }
            command.SetAction(async (parse, cancellationToken) =>
            {
                try
                {
                    service ??= RemoteRecipeService.CreateDefault();
                    var preview = operation == "generate"
                        ? await service.PlanGenerationAsync(parse.GetValue(id)!, parse.GetValue(name)!, parse.GetValue(output)!, cancellationToken)
                        : await service.PlanImportAsync(parse.GetValue(id)!, parse.GetValue(version)!, parse.GetValue(name)!, parse.GetValue(output)!, cancellationToken);
                    // JSON escaping keeps untrusted contents (including terminal escapes) inert on screen.
                    Console.WriteLine(JsonSerializer.Serialize(preview, new JsonSerializerOptions(JsonSerializerDefaults.Web)
                    {
                        WriteIndented = true
                    }));
                    if (operation == "plan" || parse.GetValue(dryRun)) return 0;
                    var fingerprint = parse.GetValue(expected);
                    bool confirmed;
                    if (parse.GetValue(yes))
                    {
                        confirmed = true;
                        if (fingerprint is null)
                            throw new InvalidOperationException("--yes exige --expect-sha256 ; examinez d’abord le plan.");
                    }
                    else
                    {
                        confirmed = confirmer($"Confirmer {operation} pour l’empreinte {preview.ConfirmationSha256} ?");
                        fingerprint ??= preview.ConfirmationSha256;
                    }
                    if (operation == "import")
                        Console.WriteLine(await service.ImportAsync(preview, confirmed, fingerprint, cancellationToken));
                    else
                        Console.WriteLine((await service.GenerateAsync(preview, confirmed, fingerprint, cancellationToken)).ProjectPath);
                    return 0;
                }
                catch (OperationCanceledException)
                {
                    Console.Error.WriteLine("Opération annulée.");
                    return 130;
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
                    or IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
                {
                    // Never echo raw parser/server text, paths or document fragments from hostile input.
                    Console.Error.WriteLine("Recette refusée : politique, confirmation, cache/provenance modifiés ou stockage indisponible. Réexaminez le plan avant toute nouvelle confirmation.");
                    return 2;
                }
            });
            root.Subcommands.Add(command);
        }
        return root;
    }

    private static bool Confirm(string prompt)
    {
        if (Console.IsInputRedirected) return false;
        Console.Write($"{prompt} [oui/non] ");
        return string.Equals(Console.ReadLine(), "oui", StringComparison.OrdinalIgnoreCase);
    }
}
