using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Serialization;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Cli;

public static class DependencyCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Command Create(DependencyUpdateService? service = null, Func<string, bool>? confirmer = null)
    {
        service ??= new DependencyUpdateService(new PackageRegistryClient());
        confirmer ??= Confirm;

        var command = new Command("deps", "Consulter et mettre à jour prudemment les dépendances d’un projet.");
        command.Aliases.Add("dependencies");
        var check = new Command("check", "Consulter l’inventaire local et, avec consentement, un paquet public sélectionné.");
        var checkProject = new Option<string?>("--project") { Description = "Dossier de projet local absolu, obligatoire." };
        var checkPackage = new Option<string?>("--package") { Description = "Nom exact d’un paquet à vérifier." };
        var checkEcosystem = new Option<string?>("--ecosystem") { Description = "Écosystème : nuget, npm, python ou cargo." };
        var allowNetwork = new Option<bool>("--allow-network")
        {
            Description = "Autoriser l’envoi du nom et de la version du paquet sélectionné au registre officiel et à OSV."
        };
        var checkJson = new Option<bool>("--json") { Description = "Afficher les résultats de lecture en JSON." };
        check.Options.Add(checkProject);
        check.Options.Add(checkPackage);
        check.Options.Add(checkEcosystem);
        check.Options.Add(allowNetwork);
        check.Options.Add(checkJson);
        check.SetAction(parse => CheckAsync(service, parse.GetValue(checkProject), parse.GetValue(checkPackage),
            parse.GetValue(checkEcosystem), parse.GetValue(allowNetwork), parse.GetValue(checkJson)));

        var update = new Command("update", "Préparer ou appliquer le diff d’un paquet, sans installation ni restauration.");
        var updateProject = new Option<string?>("--project") { Description = "Dossier de projet local absolu, obligatoire." };
        var updatePackage = new Option<string?>("--package") { Description = "Nom exact du paquet, obligatoire." };
        var updateEcosystem = new Option<string?>("--ecosystem") { Description = "Écosystème : nuget, npm, python ou cargo." };
        var target = new Option<string?>("--version") { Description = "Version cible stable explicite, obligatoire." };
        var dryRun = new Option<bool>("--dry-run") { Description = "Afficher le diff et l’empreinte sans écrire." };
        var expectedSha = new Option<string?>("--expected-sha256") { Description = "Empreinte SHA-256 du manifeste affichée lors du plan." };
        var yes = new Option<bool>("--yes") { Description = "Confirmer explicitement l’application du plan." };
        var updateJson = new Option<bool>("--json") { Description = "Afficher le plan de lecture en JSON (avec --dry-run)." };
        update.Options.Add(updateProject);
        update.Options.Add(updatePackage);
        update.Options.Add(updateEcosystem);
        update.Options.Add(target);
        update.Options.Add(dryRun);
        update.Options.Add(expectedSha);
        update.Options.Add(yes);
        update.Options.Add(updateJson);
        update.SetAction(parse => UpdateAsync(service, parse.GetValue(updateProject), parse.GetValue(updatePackage),
            parse.GetValue(updateEcosystem), parse.GetValue(target), parse.GetValue(dryRun),
            parse.GetValue(expectedSha), parse.GetValue(yes), parse.GetValue(updateJson), confirmer));

        command.Subcommands.Add(check);
        command.Subcommands.Add(update);
        return command;
    }

    private static async Task<int> CheckAsync(
        DependencyUpdateService service, string? project, string? name, string? ecosystemName, bool allowNetwork, bool json)
    {
        if (!TryProject(project, out var root))
        {
            return 2;
        }

        var inventory = service.AnalyzeProject(root);
        if (name is null && ecosystemName is null && !allowNetwork)
        {
            if (json)
            {
                WriteJson(new { inventory.Packages, inventory.Notices, Network = "non consulté" });
            }
            else
            {
                foreach (var package in inventory.Packages)
                {
                    Console.WriteLine($"{package.Ecosystem} : {package.Name} — {package.DeclaredVersion} — {package.DeclarationFile}");
                }

                foreach (var notice in inventory.Notices)
                {
                    Console.WriteLine(notice);
                }

                Console.WriteLine("Inventaire local uniquement ; versions et avis non vérifiés.");
            }

            return 0;
        }

        if (!TrySelect(inventory, name, ecosystemName, out var packageToCheck))
        {
            return 2;
        }

        var result = await service.CheckAsync(packageToCheck!, allowNetwork);
        if (json)
        {
            WriteJson(result);
        }
        else
        {
            Console.WriteLine($"{packageToCheck!.Ecosystem} : {packageToCheck.Name} — {packageToCheck.DeclaredVersion}");
            Console.WriteLine(result.Check.Update.Message);
            Console.WriteLine($"Registre : {result.Check.RegistryStatus} ({result.Check.RegistrySource})");
            Console.WriteLine($"Avis OSV : {result.Check.AdvisoryStatus} ({result.Check.AdvisorySource})");
            foreach (var advisory in result.Check.Advisories)
            {
                Console.WriteLine($"{advisory.Id} : {advisory.Summary} — {advisory.Source}");
            }

            if (result.Check.Notice is not null)
            {
                Console.WriteLine(result.Check.Notice);
            }
        }

        return 0;
    }

    private static async Task<int> UpdateAsync(
        DependencyUpdateService service, string? project, string? name, string? ecosystemName, string? targetVersion,
        bool dryRun, string? expectedSha, bool yes, bool json, Func<string, bool> confirmer)
    {
        if (!TryProject(project, out var root) || !TrySelect(service.AnalyzeProject(root), name, ecosystemName, out var package)
            || string.IsNullOrWhiteSpace(targetVersion))
        {
            if (string.IsNullOrWhiteSpace(targetVersion))
            {
                Console.Error.WriteLine("Indiquez une version cible explicite avec --version.");
            }

            return 2;
        }

        if (json && !dryRun)
        {
            Console.Error.WriteLine("--json est réservé à la lecture : utilisez --dry-run.");
            return 2;
        }

        var plan = service.CreatePlan(root, package!, targetVersion);
        if (json)
        {
            WriteJson(new
            {
                plan.Status,
                plan.FilePath,
                plan.RelativePath,
                plan.ExpectedFingerprint,
                plan.TargetVersion,
                plan.Diff,
                plan.Notice,
                Commands = Array.Empty<string>()
            });
        }
        else
        {
            Console.WriteLine($"Manifeste : {plan.FilePath}");
            Console.WriteLine($"Empreinte SHA-256 : {plan.ExpectedFingerprint ?? "indisponible"}");
            Console.WriteLine(plan.Diff);
            Console.WriteLine(plan.Notice);
            Console.WriteLine("Commandes exécutées : aucune. Aucun verrou, restauration, installation, script ni hook.");
        }

        if (!plan.CanApply)
        {
            return 2;
        }

        if (dryRun)
        {
            return 0;
        }

        if (string.IsNullOrWhiteSpace(expectedSha))
        {
            Console.Error.WriteLine("Application refusée : fournissez l’empreinte du plan précédent avec --expected-sha256.");
            return 2;
        }

        if (!yes && !confirmer("Appliquer ce diff au seul manifeste ?"))
        {
            Console.Error.WriteLine("Application annulée : confirmation explicite requise.");
            return 2;
        }

        try
        {
            await service.ApplyAsync(plan, expectedSha);
            Console.WriteLine("Seul le manifeste a été modifié ; aucune restauration ni installation n’a été exécutée.");
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or System.Security.SecurityException)
        {
            Console.Error.WriteLine($"Application refusée : {exception.Message}");
            return 2;
        }
    }

    private static bool TryProject(string? project, out string root)
    {
        root = project ?? "";
        if (string.IsNullOrWhiteSpace(project) || !Path.IsPathFullyQualified(project)
            || project.StartsWith(@"\\", StringComparison.Ordinal) || project.StartsWith("//", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Indiquez un dossier de projet local absolu existant avec --project.");
            return false;
        }

        try
        {
            root = Path.GetFullPath(project);
            if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(root)!).DriveType == DriveType.Network)
            {
                Console.Error.WriteLine("Les lecteurs réseau ne sont pas pris en charge.");
                return false;
            }

            if (Directory.Exists(root))
            {
                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
        }

        Console.Error.WriteLine("Le dossier de projet local est inaccessible ou invalide.");
        return false;
    }

    private static bool TrySelect(DependencyUpdateProjectInventory inventory, string? name, string? ecosystemName,
        out PackageUpdateInput? package)
    {
        package = null;
        if (string.IsNullOrWhiteSpace(name) || !TryEcosystem(ecosystemName, out var ecosystem))
        {
            Console.Error.WriteLine("Sélectionnez un paquet avec --package et --ecosystem (nuget, npm, python ou cargo).");
            return false;
        }

        var matches = inventory.Packages.Where(item => item.Ecosystem == ecosystem
            && string.Equals(item.Name, name, ecosystem is PackageEcosystem.NuGet or PackageEcosystem.Python
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)).Take(2).ToArray();
        if (matches.Length != 1)
        {
            Console.Error.WriteLine("Paquet absent ou déclaration ambiguë dans l’inventaire local ; aucune opération effectuée.");
            return false;
        }

        package = matches[0];
        return true;
    }

    private static bool TryEcosystem(string? text, out PackageEcosystem ecosystem)
    {
        ecosystem = text?.ToLowerInvariant() switch
        {
            "nuget" => PackageEcosystem.NuGet,
            "npm" => PackageEcosystem.Npm,
            "python" => PackageEcosystem.Python,
            "cargo" => PackageEcosystem.Cargo,
            _ => (PackageEcosystem)(-1)
        };
        return (int)ecosystem >= 0;
    }

    private static bool Confirm(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return false;
        }

        Console.Write($"{prompt} [o/N] ");
        return string.Equals(Console.ReadLine()?.Trim(), "o", StringComparison.OrdinalIgnoreCase);
    }

    private static void WriteJson<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonOptions));
}
