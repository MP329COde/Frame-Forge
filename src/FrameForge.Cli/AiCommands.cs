using System.CommandLine;
using System.Text;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Cli;

public static class AiCommands
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static Command Create(Func<AiService>? factory = null)
    {
        // Lazy: --help must not initialize a native secret store.
        factory ??= AiService.CreateDefault;
        var root = new Command("ai", "Connecter une IA locale ou par clé d'API (désactivée par défaut).");

        var providers = new Command("providers", "Lister les fournisseurs, leur politique officielle et les voies refusées.");
        providers.SetAction(_ =>
        {
            var catalog = AiProviderCatalog.LoadEmbedded();
            foreach (var provider in catalog.Providers)
            {
                Console.WriteLine($"{provider.Id} — {provider.Name}");
                Console.WriteLine($"  Politique : {provider.Policy}");
                Console.WriteLine($"  Source : {provider.PolicyUrl} (vérifié le {provider.VerifiedOn})");
            }

            Console.WriteLine();
            Console.WriteLine("Voies d'abonnement non prises en charge :");
            foreach (var route in catalog.UnsupportedRoutes)
            {
                Console.WriteLine($"{route.Id} — {route.Name}");
                Console.WriteLine($"  {route.Reason}");
                Console.WriteLine($"  Source : {route.SourceUrl} (vérifié le {route.VerifiedOn})");
            }

            return 0;
        });

        var status = new Command("status", "Afficher l'état local (aucun accès réseau).");
        var statusJson = new Option<bool>("--json") { Description = "Afficher au format JSON." };
        status.Options.Add(statusJson);
        status.SetAction(async (parse, token) => await GuardAsync(async () =>
        {
            var state = await factory().StatusAsync(token);
            if (parse.GetValue(statusJson))
            {
                Console.WriteLine(JsonSerializer.Serialize(state, Json));
            }
            else if (state is null)
            {
                Console.WriteLine("Aucune IA configurée : FrameForge fonctionne entièrement hors ligne.");
            }
            else
            {
                Console.WriteLine($"Fournisseur : {state.ProviderName} ; modèle : {state.Model} ; point de terminaison : {state.Endpoint}");
                Console.WriteLine(state.Remote
                    ? $"Service distant ; consentement d'envoi : {(state.Consented ? "accordé" : "absent")} ; clé : {(state.HasKey ? "dans le trousseau" : "aucune")}."
                    : "Service local : rien ne quitte votre machine.");
            }

            return 0;
        }));

        var connect = new Command("connect", "Configurer un fournisseur (la clé est lue sur l'entrée standard ou saisie masquée).");
        var providerArgument = new Argument<string>("provider") { Description = "Identifiant du fournisseur (voir « ai providers »)." };
        var model = new Option<string>("--model") { Required = true, Description = "Nom exact du modèle." };
        var endpoint = new Option<string?>("--endpoint") { Description = "Point de terminaison (loopback pour les modèles locaux)." };
        var stdin = new Option<bool>("--stdin") { Description = "Lire la clé d'API sur l'entrée standard." };
        var consent = new Option<bool>("--consent") { Description = "Consentir à l'envoi de vos descriptions à ce service distant." };
        connect.Arguments.Add(providerArgument);
        connect.Options.Add(model);
        connect.Options.Add(endpoint);
        connect.Options.Add(stdin);
        connect.Options.Add(consent);
        connect.SetAction(async (parse, token) => await GuardAsync(async () =>
        {
            var catalog = AiProviderCatalog.LoadEmbedded();
            var definition = catalog.FindById(parse.GetValue(providerArgument));
            if (definition is null)
            {
                Console.Error.WriteLine("Fournisseur inconnu. Voir « frameforge ai providers ».");
                return 2;
            }

            string? key = null;
            if (definition.RequiresKey || (definition.Connection == AiConnectionKind.Custom && parse.GetValue(stdin)))
            {
                key = parse.GetValue(stdin) ? await ReadKeyFromStdinAsync() : ReadKeyMasked();
            }

            Console.WriteLine($"Politique de l'éditeur : {definition.Policy}");
            Console.WriteLine($"Source officielle : {definition.PolicyUrl} (vérifié le {definition.VerifiedOn})");
            await factory().ConnectAsync(definition.Id, parse.GetValue(endpoint), parse.GetValue(model)!, key, parse.GetValue(consent), token);
            Console.WriteLine("Fournisseur configuré. Utilisez « frameforge ai test » pour vérifier la connexion.");
            return 0;
        }));

        var test = new Command("test", "Tester explicitement la connexion (envoie un message de test fixe).");
        test.SetAction(async (_, token) => await GuardAsync(async () =>
        {
            var answer = await factory().TestAsync(token);
            Console.WriteLine($"Connexion réussie. Réponse du modèle : {Sanitize(answer, 120)}");
            return 0;
        }));

        var disconnect = new Command("disconnect", "Supprimer la configuration et la clé du trousseau.");
        disconnect.SetAction(async (_, token) => await GuardAsync(async () =>
        {
            await factory().DisconnectAsync(token);
            Console.WriteLine("IA déconnectée ; clé et configuration supprimées.");
            return 0;
        }));

        var log = new Command("log", "Afficher le journal local de ce qui a été envoyé (sans clé).");
        log.SetAction(async (_, token) => await GuardAsync(async () =>
        {
            foreach (var entry in await factory().ReadAuditAsync(20, token))
            {
                Console.WriteLine($"{entry.Timestamp:u} {entry.ProviderId} {entry.Model} [{entry.Purpose}]");
                Console.WriteLine(JsonSerializer.Serialize(entry.SentText));
            }

            return 0;
        }));

        foreach (var command in new[] { providers, status, connect, test, disconnect, log })
        {
            root.Subcommands.Add(command);
        }

        return root;
    }

    /// <summary>Used by <c>describe --ai</c>. Returns exit code 0 with the validated suggestion, otherwise a failure code.</summary>
    public static async Task<(int ExitCode, AiSuggestion? Suggestion)> RefineAsync(
        AiService service, string providerId, string description, FrameworkCatalog frameworks, bool confirmSend, CancellationToken token)
    {
        try
        {
            var status = await service.StatusAsync(token);
            if (status is null || !string.Equals(status.ProviderId, providerId, StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"Le fournisseur « {providerId} » n'est pas configuré. Utilisez « frameforge ai connect ».");
                return (2, null);
            }

            var modules = ModuleCatalog.LoadEmbedded();
            if (status.Remote)
            {
                if (!status.Consented)
                {
                    Console.Error.WriteLine("Le consentement d'envoi à ce service distant est absent. Reconnectez-le avec --consent.");
                    return (2, null);
                }

                if (!confirmSend)
                {
                    Console.Error.WriteLine("Envoi distant non effectué. Voici exactement ce qui serait envoyé à " + status.ProviderName + " :");
                    Console.Error.WriteLine(AiService.Preview(description, frameworks, modules).ToPreview());
                    Console.Error.WriteLine("Relancez avec --confirm-send pour l'envoyer.");
                    return (2, null);
                }
            }

            return (0, await service.RefineAsync(description, frameworks, modules, token));
        }
        catch (Exception exception) when (exception is AiResponseException or ArgumentException or InvalidOperationException
            or InvalidDataException or IOException)
        {
            Console.Error.WriteLine(Sanitize(exception.Message, 300));
            return (1, null);
        }
    }

    public static void PrintSuggestion(AiSuggestion suggestion)
    {
        Console.WriteLine("Suggestions de l'IA (validées contre le catalogue local, rien n'est exécuté) :");
        foreach (var item in suggestion.Frameworks)
        {
            Console.WriteLine($"  Framework {item.Name} ({item.Id}) — {item.Reason}");
        }

        foreach (var item in suggestion.Modules)
        {
            Console.WriteLine($"  Module {item.Name} ({item.Id}) — {item.Reason}");
        }

        foreach (var warning in suggestion.Warnings)
        {
            Console.WriteLine($"  {warning}");
        }

        if (!string.IsNullOrWhiteSpace(suggestion.Notes))
        {
            Console.WriteLine($"  Notes : {suggestion.Notes}");
        }
    }

    private static async Task<int> GuardAsync(Func<Task<int>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception exception) when (exception is AiResponseException or ArgumentException or InvalidOperationException
            or InvalidDataException or IOException or PlatformNotSupportedException)
        {
            // Messages are written by this code base and never contain the key.
            Console.Error.WriteLine(Sanitize(exception.Message, 300));
            return 1;
        }
    }

    private static string Sanitize(string value, int max)
    {
        var builder = new StringBuilder();
        foreach (var character in value.Take(max))
        {
            builder.Append(char.IsControl(character) ? ' ' : character);
        }

        return builder.ToString();
    }

    private static async Task<string> ReadKeyFromStdinAsync()
    {
        var line = await Console.In.ReadLineAsync();
        return line?.Trim() ?? "";
    }

    private static string ReadKeyMasked()
    {
        if (Console.IsInputRedirected)
        {
            throw new InvalidOperationException("Utilisez --stdin pour l'entrée redirigée.");
        }

        Console.Error.Write("Clé d'API : ");
        var value = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (key.Key == ConsoleKey.Backspace && value.Length > 0)
            {
                value.Length--;
            }
            else if (!char.IsControl(key.KeyChar) && value.Length < 1024)
            {
                value.Append(key.KeyChar);
            }
        }

        Console.Error.WriteLine();
        return value.ToString();
    }
}
