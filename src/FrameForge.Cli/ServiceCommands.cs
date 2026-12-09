using System.CommandLine;
using System.Text.Json;
using FrameForge.Infrastructure;

namespace FrameForge.Cli;

public static class ServiceCommands
{
    public static Command Create(ContainerServiceLifecycle? lifecycle = null, Func<string, bool>? confirmer = null)
    {
        lifecycle ??= new ContainerServiceLifecycle();
        confirmer ??= Confirm;
        var root = new Command("services", "Gérer les services locaux validés.");
        var list = new Command("list", "Afficher les services et leur état local.");
        var json = new Option<bool>("--json") { Description = "Afficher l'inventaire au format JSON." };
        list.Options.Add(json);
        list.SetAction(async parse =>
        {
            var services = await lifecycle.ListAsync();
            if (parse.GetValue(json))
            {
                Console.WriteLine(JsonSerializer.Serialize(services, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
            }
            else
            {
                foreach (var service in services)
                {
                    Console.WriteLine($"{service.Id} — {service.State} — {service.Image}");
                }
            }

            return 0;
        });
        root.Subcommands.Add(list);

        foreach (var action in new[] { "up", "down", "logs" })
        {
            var command = new Command(action, action switch
            {
                "up" => "Démarrer un service.",
                "down" => "Arrêter et supprimer son conteneur.",
                _ => "Afficher les journaux récents."
            });
            var service = new Argument<string>("service") { Description = "Identifiant exact du service." };
            var dryRun = new Option<bool>("--dry-run") { Description = "Afficher le plan sans exécution." };
            var yes = new Option<bool>("--yes") { Description = "Confirmer la mutation." };
            var network = new Option<bool>("--allow-network") { Description = "Autoriser le téléchargement réseau de l'image." };
            command.Arguments.Add(service);
            command.Options.Add(dryRun);
            if (action is "up" or "down")
            {
                command.Options.Add(yes);
            }

            if (action == "up")
            {
                command.Options.Add(network);
            }

            command.SetAction(async parse =>
            {
                try
                {
                    var id = parse.GetValue(service) ?? string.Empty;
                    var plan = lifecycle.Describe(id, action);
                    var simulate = parse.GetValue(dryRun);
                    Console.WriteLine(plan);
                    var allowNetwork = action == "up" && parse.GetValue(network);
                    if (!simulate && action == "up" && !allowNetwork)
                    {
                        Console.Error.WriteLine("Le démarrage exige --allow-network.");
                        return 2;
                    }

                    var confirmed = simulate || action == "logs" || parse.GetValue(yes)
                        || confirmer($"Confirmer l'opération {action} ?");
                    var result = await lifecycle.ExecuteAsync(id, action, simulate, confirmed, allowNetwork);
                    if (!result.Success)
                    {
                        Console.Error.WriteLine(result.Message);
                        return 1;
                    }

                    Console.WriteLine(result.Message);
                    return 0;
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
                {
                    Console.Error.WriteLine(exception.Message);
                    return 2;
                }
            });
            root.Subcommands.Add(command);
        }

        return root;
    }

    private static bool Confirm(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return false;
        }

        Console.Write($"{prompt} [oui/non] ");
        var response = Console.ReadLine();
        return string.Equals(response, "oui", StringComparison.OrdinalIgnoreCase)
            || string.Equals(response, "o", StringComparison.OrdinalIgnoreCase);
    }
}
