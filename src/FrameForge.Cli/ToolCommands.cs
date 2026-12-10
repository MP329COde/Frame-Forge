using System.CommandLine;
using System.Text.Json;
using FrameForge.Infrastructure;

namespace FrameForge.Cli;

public static class ToolCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static Command Create(
        LocalEnvironmentDoctor? doctor = null,
        LocalRuntimeManager? runtimeManager = null,
        RuntimePinService? pinService = null,
        Func<string, bool>? confirmer = null)
    {
        doctor ??= new LocalEnvironmentDoctor();
        runtimeManager ??= new LocalRuntimeManager();
        pinService ??= new RuntimePinService();
        confirmer ??= prompt => Confirm(false, prompt);

        var command = new Command("tools", "Inventorier et gérer localement les versions d'outils.");
        var listCommand = new Command("list", "Afficher l'inventaire réel des outils et gestionnaires locaux.");
        var addCommand = CreateMutationCommand("add", "Installer une version exacte d'un gestionnaire local.");
        var updateCommand = CreateMutationCommand("update", "Installer une version exacte avec le vecteur de mise à jour sûr.");
        var useCommand = new Command("use", "Écrire une version de projet dans un fichier reconnu, sans modifier l'environnement.");

        var addManagerArgument = new Argument<string>("manager")
        {
            Description = "Gestionnaire pris en charge : fnm, uv ou rustup."
        };
        var updateManagerArgument = new Argument<string>("manager")
        {
            Description = "Gestionnaire pris en charge : fnm, uv ou rustup."
        };
        var useManagerArgument = new Argument<string>("manager")
        {
            Description = "Gestionnaire pris en charge : fnm, uv ou rustup."
        };
        var addVersionArgument = new Argument<string>("version")
        {
            Description = "Version exacte, sans alias tel que latest ou stable."
        };
        var updateVersionArgument = new Argument<string>("version")
        {
            Description = "Version exacte, sans alias tel que latest ou stable."
        };
        var useVersionArgument = new Argument<string>("version")
        {
            Description = "Version exacte à épingler dans le projet."
        };
        var listJsonOption = new Option<bool>("--json") { Description = "Afficher l'inventaire au format JSON." };
        var addDryRunOption = new Option<bool>("--dry-run") { Description = "Afficher la commande sans l'exécuter." };
        var addAllowNetworkOption = new Option<bool>("--allow-network") { Description = "Autoriser explicitement le téléchargement de l'outil." };
        var addYesOption = new Option<bool>("--yes") { Description = "Confirmer explicitement l'installation." };
        var updateDryRunOption = new Option<bool>("--dry-run") { Description = "Afficher la commande sans l'exécuter." };
        var updateAllowNetworkOption = new Option<bool>("--allow-network") { Description = "Autoriser explicitement le téléchargement de l'outil." };
        var updateYesOption = new Option<bool>("--yes") { Description = "Confirmer explicitement l'installation." };
        var projectOption = new Option<string?>("--project") { Description = "Dossier de projet local absolu (obligatoire)." };
        var useDryRunOption = new Option<bool>("--dry-run") { Description = "Afficher le changement sans écrire de fichier." };
        var useYesOption = new Option<bool>("--yes") { Description = "Confirmer explicitement la création ou le remplacement." };
        var expectedShaOption = new Option<string?>("--expected-sha256")
        {
            Description = "Empreinte SHA-256 actuelle exigée pour remplacer un fichier existant."
        };

        listCommand.Options.Add(listJsonOption);
        addCommand.Arguments.Add(addManagerArgument);
        addCommand.Arguments.Add(addVersionArgument);
        addCommand.Options.Add(addDryRunOption);
        addCommand.Options.Add(addAllowNetworkOption);
        addCommand.Options.Add(addYesOption);
        updateCommand.Arguments.Add(updateManagerArgument);
        updateCommand.Arguments.Add(updateVersionArgument);
        updateCommand.Options.Add(updateDryRunOption);
        updateCommand.Options.Add(updateAllowNetworkOption);
        updateCommand.Options.Add(updateYesOption);
        useCommand.Arguments.Add(useManagerArgument);
        useCommand.Arguments.Add(useVersionArgument);
        useCommand.Options.Add(projectOption);
        useCommand.Options.Add(useDryRunOption);
        useCommand.Options.Add(useYesOption);
        useCommand.Options.Add(expectedShaOption);

        listCommand.SetAction(async parseResult =>
            await ListAsync(doctor, parseResult.GetValue(listJsonOption)));
        addCommand.SetAction(parseResult =>
            ManageAsync(
                doctor,
                runtimeManager,
                RuntimeAction.Install,
                parseResult.GetValue(addManagerArgument) ?? string.Empty,
                parseResult.GetValue(addVersionArgument) ?? string.Empty,
                parseResult.GetValue(addDryRunOption),
                parseResult.GetValue(addAllowNetworkOption),
                parseResult.GetValue(addYesOption),
                confirmer));
        updateCommand.SetAction(parseResult =>
            ManageAsync(
                doctor,
                runtimeManager,
                RuntimeAction.Update,
                parseResult.GetValue(updateManagerArgument) ?? string.Empty,
                parseResult.GetValue(updateVersionArgument) ?? string.Empty,
                parseResult.GetValue(updateDryRunOption),
                parseResult.GetValue(updateAllowNetworkOption),
                parseResult.GetValue(updateYesOption),
                confirmer));
        useCommand.SetAction(parseResult =>
            UseAsync(
                pinService,
                parseResult.GetValue(useManagerArgument) ?? string.Empty,
                parseResult.GetValue(useVersionArgument) ?? string.Empty,
                parseResult.GetValue(projectOption),
                parseResult.GetValue(useDryRunOption),
                parseResult.GetValue(useYesOption),
                parseResult.GetValue(expectedShaOption),
                confirmer));

        command.Subcommands.Add(listCommand);
        command.Subcommands.Add(addCommand);
        command.Subcommands.Add(updateCommand);
        command.Subcommands.Add(useCommand);
        return command;
    }

    private static Command CreateMutationCommand(string name, string description) => new(name, description);

    private static async Task<int> ListAsync(LocalEnvironmentDoctor doctor, bool asJson)
    {
        var diagnostic = await doctor.CheckAsync();
        var managers = diagnostic.Checks
            .Where(check => check.Name is "fnm" or "uv" or "rustup")
            .ToArray();
        var tools = diagnostic.Checks
            .Where(check => check.Name is not ("fnm" or "uv" or "rustup"))
            .ToArray();

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { Managers = managers, Tools = tools }, JsonOptions));
            return 0;
        }

        Console.WriteLine("Gestionnaires de versions — inventaire local réel");
        foreach (var manager in managers)
        {
            Console.WriteLine($"- {manager.Name}: {(manager.Available ? "disponible" : "indisponible")} — {manager.Details}");
        }

        Console.WriteLine("Autres outils vérifiés");
        foreach (var tool in tools)
        {
            var versions = tool.DetectedVersions.Count == 0
                ? string.Empty
                : $" — versions détectées : {string.Join(", ", tool.DetectedVersions)}";
            Console.WriteLine($"- {tool.Name}: {(tool.Available ? "disponible" : "indisponible")}{versions} — {tool.Details}");
        }

        return 0;
    }

    private static async Task<int> ManageAsync(
        LocalEnvironmentDoctor doctor,
        LocalRuntimeManager runtimeManager,
        RuntimeAction action,
        string managerName,
        string version,
        bool dryRun,
        bool allowNetwork,
        bool yes,
        Func<string, bool> confirmer)
    {
        if (!TryParseManager(managerName, out var manager))
        {
            Console.Error.WriteLine($"Gestionnaire non pris en charge : {managerName}. Utilisez fnm, uv ou rustup.");
            return 2;
        }

        ProcessCommand command;
        try
        {
            command = LocalRuntimeManager.Resolve(new RuntimeOperation(manager, action, version));
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }

        var diagnostic = await doctor.CheckAsync();
        var managerCheck = diagnostic.Checks.FirstOrDefault(check =>
            string.Equals(check.Name, managerName, StringComparison.OrdinalIgnoreCase));
        if (managerCheck is null || !managerCheck.Available)
        {
            Console.Error.WriteLine(
                $"{managerName} n'est pas disponible localement ; aucune installation système ni installation du gestionnaire ne sera tentée.");
            return 2;
        }

        var vector = string.Join(" ", new[] { command.Executable }.Concat(command.Arguments));
        Console.WriteLine($"{(dryRun ? "Simulation" : "Opération prévue")} : {vector}");
        Console.WriteLine("Portée : installation gérée par le gestionnaire local sélectionné ; réseau requis.");
        if (dryRun)
        {
            Console.WriteLine("Aucune commande exécutée.");
            return 0;
        }

        if (!allowNetwork)
        {
            Console.Error.WriteLine("L'opération est annulée : confirmez l'accès réseau avec --allow-network.");
            return 2;
        }

        var prompt = $"Confirmer {action.ToString().ToLowerInvariant()} {version} via {managerName} (téléchargement réseau) ?";
        if (!yes && !confirmer(prompt))
        {
            Console.Error.WriteLine("Opération annulée : confirmation explicite requise.");
            return 2;
        }

        var result = await runtimeManager.ExecuteAsync(new RuntimeOperation(manager, action, version));
        if (!result.Started || result.ExitCode != 0)
        {
            Console.Error.WriteLine(
                $"{managerName} a échoué (code {result.ExitCode?.ToString() ?? "inconnu"}) : {result.GetFailureDetails("aucun détail fourni")}");
            return 1;
        }

        Console.WriteLine($"{managerName} a terminé avec le code {result.ExitCode}.");
        if (!string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            Console.WriteLine(result.StandardOutput.TrimEnd());
        }

        if (!string.IsNullOrWhiteSpace(result.StandardError))
        {
            Console.Error.WriteLine(result.StandardError.TrimEnd());
        }

        return 0;
    }

    private static Task<int> UseAsync(
        RuntimePinService pinService,
        string managerName,
        string version,
        string? projectDirectory,
        bool dryRun,
        bool yes,
        string? expectedSha256,
        Func<string, bool> confirmer)
    {
        if (!TryParseManager(managerName, out var manager))
        {
            Console.Error.WriteLine($"Gestionnaire non pris en charge : {managerName}. Utilisez fnm, uv ou rustup.");
            return Task.FromResult(2);
        }

        if (string.IsNullOrWhiteSpace(projectDirectory))
        {
            Console.Error.WriteLine("tools use exige un dossier explicitement choisi avec --project <chemin-absolu>.");
            return Task.FromResult(2);
        }

        RuntimePinPlan plan;
        try
        {
            plan = pinService.Plan(projectDirectory, manager, version);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException)
        {
            Console.Error.WriteLine(exception.Message);
            return Task.FromResult(2);
        }

        if (plan.IsNoOp)
        {
            Console.WriteLine($"Déjà épinglé : {plan.FileName} ({plan.ExistingSha256}). Aucun changement.");
            return Task.FromResult(0);
        }

        Console.WriteLine($"{(dryRun ? "Simulation" : "Plan")} : {plan.FileName} dans le projet sélectionné.");
        Console.WriteLine($"Projet : {plan.ProjectDirectory}");
        Console.WriteLine($"Contenu : {plan.Contents.TrimEnd()}");
        Console.WriteLine("Aucun PATH, profil utilisateur, version par défaut ou réglage global ne sera modifié.");
        if (plan.ExistingSha256 is not null)
        {
            Console.WriteLine($"Fichier existant — SHA-256 actuelle : {plan.ExistingSha256}");
        }

        if (dryRun)
        {
            Console.WriteLine("Aucun fichier écrit.");
            return Task.FromResult(0);
        }

        if (plan.ExistingSha256 is not null
            && (!RuntimePinService.IsSha256(expectedSha256)
                || !string.Equals(expectedSha256, plan.ExistingSha256, StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine("Le remplacement exige --expected-sha256 avec cette empreinte exacte.");
            return Task.FromResult(2);
        }

        if (!yes && !confirmer($"Écrire {plan.FileName} dans le dossier de projet sélectionné ?"))
        {
            Console.Error.WriteLine("Écriture annulée : confirmation explicite requise.");
            return Task.FromResult(2);
        }

        try
        {
            var result = pinService.Apply(plan, expectedSha256);
            Console.WriteLine($"Fichier {(result.Changed ? "écrit" : "inchangé")} : {result.FilePath} (SHA-256 {result.Sha256}).");
            return Task.FromResult(0);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException)
        {
            Console.Error.WriteLine(exception.Message);
            return Task.FromResult(2);
        }
    }

    private static bool Confirm(bool yes, string prompt)
    {
        if (yes)
        {
            return true;
        }

        if (Console.IsInputRedirected)
        {
            return false;
        }

        Console.Write($"{prompt} [oui/non] ");
        var response = Console.ReadLine();
        return string.Equals(response, "oui", StringComparison.OrdinalIgnoreCase)
            || string.Equals(response, "o", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseManager(string value, out RuntimeManager manager)
    {
        manager = value.ToLowerInvariant() switch
        {
            "fnm" => RuntimeManager.Fnm,
            "uv" => RuntimeManager.Uv,
            "rustup" => RuntimeManager.Rustup,
            _ => (RuntimeManager)(-1)
        };
        return Enum.IsDefined(manager);
    }
}
