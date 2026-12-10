using System.Globalization;
using System.Text.Json;
using FrameForge.Infrastructure;
using FrameForge.Server.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FrameForge.Server;

internal static class ServerAdminCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static async Task<int> ExecuteAsync(string[] args)
    {
        if (args.Length == 1 && args[0] is "--help" or "-h" or "help")
        {
            PrintHelp();
            return 0;
        }

        try
        {
            if (args.Length > 0 && args[0] == "database")
            {
                return ExecuteDatabase(args[1..]);
            }

            if (args.Length < 2 || !string.Equals(args[0], "keys", StringComparison.Ordinal))
            {
                PrintHelp();
                return 2;
            }

            var command = args[1];
            var (name, scopes, expiresAtUtc, id) = ParseOptions(args[2..]);
            await using var app = ServerApplication.Create(["--Logging:LogLevel:Default", "Warning"]);
            await app.Services.GetRequiredService<ServerDatabaseInitializer>()
                .StartAsync(CancellationToken.None);
            var store = app.Services.GetRequiredService<ServerAccessKeyStore>();

            switch (command)
            {
                case "create" when name is not null && scopes is not null && id is null:
                    var created = await store.CreateAsync(name, scopes, expiresAtUtc);
                    Console.WriteLine(JsonSerializer.Serialize(
                        new { created.Key.Id, created.Key.Name, created.Key.Scopes, created.Key.CreatedAtUtc, created.Key.ExpiresAtUtc, secret = created.Secret },
                        JsonOptions));
                    return 0;
                case "list" when name is null && scopes is null && expiresAtUtc is null && id is null:
                    Console.WriteLine(JsonSerializer.Serialize(await store.ListAsync(), JsonOptions));
                    return 0;
                case "revoke" when id is not null && name is null && scopes is null && expiresAtUtc is null:
                    if (!await store.RevokeAsync(id))
                    {
                        Console.Error.WriteLine("Clé introuvable, invalide ou déjà révoquée.");
                        return 1;
                    }

                    Console.WriteLine("Clé révoquée.");
                    return 0;
                default:
                    PrintHelp();
                    return 2;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidOperationException
            or IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }
    }

    private static int ExecuteDatabase(string[] args)
    {
        var builder = WebApplication.CreateBuilder([]);
        var provider = builder.Configuration[ServerDatabaseOptions.ProviderConfigurationKey];
        if (provider is not null && !string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Les commandes de sauvegarde et restauration nécessitent le fournisseur SQLite.");
        }

        if (args.Length == 3 && args[0] == "backup" && args[1] == "--destination")
        {
            var storage = new ServerStorageOptions(builder.Configuration[ServerStorageOptions.DataDirectoryConfigurationKey], builder.Environment.ContentRootPath);
            ServerDatabaseBackup.Copy(storage.DatabasePath, args[2]);
            Console.WriteLine("Sauvegarde SQLite créée.");
            return 0;
        }

        if (args.Length == 5 && args[0] == "restore" && args[1] == "--source" && args[3] == "--destination-directory")
        {
            var storage = new ServerStorageOptions(args[4], Environment.CurrentDirectory);
            ServerDatabaseBackup.Copy(args[2], storage.DatabasePath);
            Console.WriteLine("Base SQLite restaurée dans un nouveau fichier.");
            return 0;
        }

        PrintHelp();
        return 2;
    }

    private static (string? Name, string[]? Scopes, DateTime? ExpiresAtUtc, string? Id) ParseOptions(string[] args)
    {
        string? name = null;
        string[]? scopes = null;
        DateTime? expiresAtUtc = null;
        string? id = null;
        for (var index = 0; index < args.Length; index++)
        {
            if (index + 1 >= args.Length)
            {
                throw new ArgumentException($"Valeur manquante après « {args[index]} ».");
            }

            var value = args[++index];
            switch (args[index - 1])
            {
                case "--name" when name is null:
                    name = value;
                    break;
                case "--scopes" when scopes is null:
                    scopes = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    break;
                case "--expires-at" when expiresAtUtc is null:
                    var separator = value.IndexOf('T');
                    var hasOffset = value.EndsWith("Z", StringComparison.OrdinalIgnoreCase)
                        || value.Contains('+')
                        || (separator >= 0 && value.LastIndexOf('-') > separator);
                    if (!hasOffset || !DateTimeOffset.TryParse(
                        value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiresAt))
                    {
                        throw new ArgumentException("La date d'expiration doit être ISO 8601 avec fuseau horaire.");
                    }

                    expiresAtUtc = expiresAt.UtcDateTime;
                    break;
                case "--id" when id is null:
                    id = value;
                    break;
                default:
                    throw new ArgumentException($"Option inconnue ou répétée : « {args[index - 1]} ».");
            }
        }

        return (name, scopes, expiresAtUtc, id);
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            Administration locale des clés FrameForge :
              admin keys create --name <nom> --scopes read[,write] [--expires-at <date ISO 8601>]
              admin keys list
              admin keys revoke --id <identifiant>
              admin database backup --destination <nouveau-fichier>
              admin database restore --source <sauvegarde> --destination-directory <répertoire-existant>

            La création affiche le secret une seule fois ; seul son hash est conservé.
            La lecture API est publique par défaut. Pour exiger une clé Bearer sur les routes
            de données et OpenAPI, démarrez le serveur avec FrameForge__RequireApiKey=true.
            Le contrôle des scopes et de l'expiration s'applique dans ce mode ; /api/v1/health
            reste public. Les commandes locales utilisent FrameForge__DataDirectory si défini.
            La restauration crée une nouvelle base et ne remplace jamais une base existante.
            """);
    }
}
