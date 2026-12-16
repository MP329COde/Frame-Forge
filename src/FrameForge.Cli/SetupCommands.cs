using System.CommandLine;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Cli;

/// <summary>Assistant « Préparer mon poste » : analyse, plans et installations confirmées. Rien n'est installé sans <c>setup install</c>.</summary>
public static class SetupCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public sealed record Dependencies(
        ToolchainCatalog Catalog,
        RecipeCatalog Recipes,
        LocalEnvironmentDoctor Doctor,
        ToolSetupChoiceStore Choices,
        Func<ToolInstallEngine> EngineFactory,
        ToolchainOs Os,
        string Architecture,
        Func<string, bool> Confirm);

    public static Dependencies CreateDefaults()
    {
        var doctor = new LocalEnvironmentDoctor();
        var catalog = ToolchainCatalog.LoadEmbedded();
        return new Dependencies(
            catalog,
            RecipeCatalog.LoadEmbedded(),
            doctor,
            new ToolSetupChoiceStore(),
            () => new ToolInstallEngine(catalog, new LocalInstallProcessRunner(), new HttpInstallDownloader(),
                token => doctor.CheckAsync(token), new FileInstallJournal()),
            ToolchainCatalog.CurrentOs() ?? ToolchainOs.Linux,
            ToolSetupAnalyzer.CurrentArchitecture(),
            prompt =>
            {
                if (Console.IsInputRedirected)
                {
                    return false;
                }

                Console.Write($"{prompt} [o/N] ");
                return string.Equals(Console.ReadLine()?.Trim(), "o", StringComparison.OrdinalIgnoreCase);
            });
    }

    public static Command Create(Dependencies? dependencies = null)
    {
        var deps = dependencies ?? CreateDefaults();
        var json = new Option<bool>("--json") { Description = "Sortie JSON non interactive." };
        var command = new Command("setup", "Préparer mon poste : analyser les outils, proposer et installer avec votre accord.");
        command.Options.Add(json);
        command.SetAction(async parseResult => await AnalyzeAsync(deps, parseResult.GetValue(json)));

        var toolArgument = new Argument<string>("outil") { Description = "Identifiant de l'outil (voir « frameforge setup »)." };
        var method = new Option<string?>("--method") { Description = "Identifiant de la méthode (voir « setup plan »)." };

        var plan = new Command("plan", "Afficher le plan complet d'une méthode : commandes exactes, hôtes réseau, éléments modifiés.");
        plan.Arguments.Add(toolArgument);
        var planMethod = new Option<string?>("--method") { Description = method.Description };
        var planJson = new Option<bool>("--json") { Description = "Sortie JSON." };
        plan.Options.Add(planMethod);
        plan.Options.Add(planJson);
        plan.SetAction(async parseResult => await PlanAsync(deps, parseResult.GetValue(toolArgument) ?? string.Empty,
            parseResult.GetValue(planMethod), parseResult.GetValue(planJson)));

        var install = new Command("install", "Installer un outil avec une méthode choisie, après plan, consentement réseau et confirmation.");
        var installTool = new Argument<string>("outil") { Description = toolArgument.Description };
        install.Arguments.Add(installTool);
        var installMethod = new Option<string?>("--method") { Description = method.Description };
        var dryRun = new Option<bool>("--dry-run") { Description = "Afficher le plan sans rien exécuter." };
        var allowNetwork = new Option<bool>("--allow-network") { Description = "Consentement réseau explicite (hôtes affichés dans le plan)." };
        var yes = new Option<bool>("--yes") { Description = "Confirmer ce plan et cette méthode." };
        var updateProfile = new Option<bool>("--update-profile") { Description = "Ajouter le bloc proposé à votre profil shell (diff exact affiché, sauvegarde créée)." };
        var timeout = new Option<int>("--timeout-minutes") { Description = "Délai maximal (1 à 60 minutes).", DefaultValueFactory = _ => 20 };
        foreach (var option in new Option[] { installMethod, dryRun, allowNetwork, yes, updateProfile, timeout })
        {
            install.Options.Add(option);
        }

        install.SetAction(async (parseResult, cancellationToken) => await InstallAsync(
            deps,
            parseResult.GetValue(installTool) ?? string.Empty,
            parseResult.GetValue(installMethod),
            parseResult.GetValue(dryRun),
            parseResult.GetValue(allowNetwork),
            parseResult.GetValue(yes),
            parseResult.GetValue(updateProfile),
            parseResult.GetValue(timeout),
            cancellationToken));

        var skip = new Command("skip", "Ignorer un outil : l'assistant ne le proposera plus et les limites sont indiquées.");
        var skipTool = new Argument<string>("outil") { Description = toolArgument.Description };
        skip.Arguments.Add(skipTool);
        skip.SetAction(parseResult => Skip(deps, parseResult.GetValue(skipTool) ?? string.Empty, true));
        var unskip = new Command("unskip", "Reproposer un outil précédemment ignoré.");
        var unskipTool = new Argument<string>("outil") { Description = toolArgument.Description };
        unskip.Arguments.Add(unskipTool);
        unskip.SetAction(parseResult => Skip(deps, parseResult.GetValue(unskipTool) ?? string.Empty, false));
        var reset = new Command("reset", "Effacer tous les refus et rejouer l'assistant au prochain lancement du bureau.");
        reset.SetAction(_ =>
        {
            deps.Choices.Reset();
            Console.WriteLine("Choix de l'assistant effacés : aucun outil n'est plus ignoré.");
            return 0;
        });

        command.Subcommands.Add(plan);
        command.Subcommands.Add(install);
        command.Subcommands.Add(skip);
        command.Subcommands.Add(unskip);
        command.Subcommands.Add(reset);
        return command;
    }

    private static int Skip(Dependencies deps, string toolId, bool skip)
    {
        if (deps.Catalog.FindTool(toolId) is not { } tool)
        {
            Console.Error.WriteLine($"Outil inconnu : {toolId}. Lancez « frameforge setup » pour la liste.");
            return 2;
        }

        if (skip)
        {
            deps.Choices.Skip(tool.Id);
            Console.WriteLine($"{tool.Name} ignoré. Rien n'est installé et rien n'est bloqué dans l'application.");
            Console.WriteLine(ToolLimitationAdvisor.For(deps.Catalog, deps.Recipes, tool.Id).Message);
        }
        else
        {
            deps.Choices.Unskip(tool.Id);
            Console.WriteLine($"{tool.Name} sera de nouveau proposé.");
        }

        return 0;
    }

    private static async Task<ToolSetupReport> AnalyzeReportAsync(Dependencies deps)
    {
        var diagnostic = await deps.Doctor.CheckAsync();
        return ToolSetupAnalyzer.Analyze(deps.Catalog, diagnostic, deps.Os, deps.Architecture, deps.Choices.Load().SkippedToolIds);
    }

    private static async Task<int> AnalyzeAsync(Dependencies deps, bool asJson)
    {
        var report = await AnalyzeReportAsync(deps);
        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                os = report.Os.ToString().ToLowerInvariant(),
                architecture = report.Architecture,
                verifiedOn = deps.Catalog.VerifiedOn,
                tools = report.Tools.Select(status => new
                {
                    id = status.Tool.Id,
                    name = status.Tool.Name,
                    state = status.State.ToString().ToLowerInvariant(),
                    version = status.Version,
                    skipped = status.Skipped,
                    limitation = status.NeedsAttention ? ToolLimitationAdvisor.For(deps.Catalog, deps.Recipes, status.Tool.Id).Message : null,
                    methods = status.Methods.Select(item => new
                    {
                        id = item.Id,
                        label = item.Label,
                        rank = item.Rank.ToString().ToLowerInvariant(),
                        automated = item.IsAutomated,
                        admin = item.Admin.ToString().ToLowerInvariant(),
                        officialUrl = item.OfficialUrl
                    })
                })
            }, JsonOptions));
            return 0;
        }

        Console.WriteLine($"Préparer mon poste — {report.Os}, {report.Architecture} (matrice vérifiée le {deps.Catalog.VerifiedOn})");
        Console.WriteLine("Aucune installation n'est lancée par cette commande. Utilisez « frameforge setup plan <outil> » puis « setup install ».");
        foreach (var status in report.Tools)
        {
            var state = status.State switch
            {
                ToolSetupState.Present => $"présent{(status.Version is null ? string.Empty : " " + status.Version)}",
                ToolSetupState.TooOld => $"trop ancien ({status.Version})",
                _ => status.Skipped ? "absent (ignoré)" : "absent"
            };
            Console.WriteLine($"- {status.Tool.Name} [{status.Tool.Id}] : {state}");
            if (status.NeedsAttention && !status.Skipped)
            {
                if (status.Methods.Count == 0)
                {
                    Console.WriteLine($"    Installation manuelle requise sur ce système : {status.Tool.OfficialUrl}");
                }

                foreach (var item in status.Methods)
                {
                    Console.WriteLine($"    {RankLabel(item.Rank)} {item.Id} — {item.Label}{(item.IsAutomated ? string.Empty : " (manuel)")}");
                }
            }
        }

        return 0;
    }

    private static string RankLabel(ToolchainMethodRank rank) => rank switch
    {
        ToolchainMethodRank.Recommended => "[Recommandé]",
        ToolchainMethodRank.Flexible => "[Plus flexible]",
        _ => "[Manuel]"
    };

    private static bool TryResolve(Dependencies deps, string toolId, string? methodId, ToolSetupReport report, out ToolInstallPlan? plan)
    {
        plan = null;
        if (deps.Catalog.FindTool(toolId) is not { } tool)
        {
            Console.Error.WriteLine($"Outil inconnu : {toolId}.");
            return false;
        }

        var status = report.Tools.First(item => item.Tool.Id == tool.Id);
        var chosen = methodId ?? status.RecommendedMethod?.Id;
        if (chosen is null)
        {
            Console.Error.WriteLine($"Installation manuelle requise sur ce système : {tool.OfficialUrl}");
            return false;
        }

        try
        {
            plan = ToolInstallPlanner.Plan(deps.Catalog, tool.Id, chosen, deps.Os, deps.Architecture, report);
            return true;
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine($"{exception.Message} Méthodes : {string.Join(", ", status.Methods.Select(item => item.Id))}.");
            return false;
        }
    }

    private static void PrintPlan(ToolInstallPlan plan)
    {
        var method = plan.Method;
        Console.WriteLine($"Plan : {plan.Tool.Name} — {method.Label} ({RankLabel(method.Rank)})");
        Console.WriteLine(method.Summary);
        Console.WriteLine($"Droits administrateur : {method.Admin switch { ToolchainAdminLevel.None => "aucun", ToolchainAdminLevel.Prompted => "le système peut demander une autorisation", _ => "requis (méthode non exécutée par FrameForge)" }}");
        Console.WriteLine($"Durée indicative : environ {method.EstimatedMinutes} min");
        Console.WriteLine("Éléments modifiés sur la machine :");
        foreach (var item in method.Modifies)
        {
            Console.WriteLine($"  - {item}");
        }

        if (plan.NetworkHosts.Count > 0)
        {
            Console.WriteLine($"Hôtes réseau contactés : {string.Join(", ", plan.NetworkHosts)}");
        }

        if (plan.Steps.Count > 0)
        {
            Console.WriteLine("Commandes exactes :");
            foreach (var step in plan.Steps)
            {
                Console.WriteLine($"  {step.Number}. {step.CommandLine}");
            }
        }

        if (plan.ManualCommands.Count > 0)
        {
            Console.WriteLine("Installation manuelle requise — commande officielle à copier :");
            foreach (var line in plan.ManualCommands)
            {
                Console.WriteLine($"  {line}");
            }
        }

        if (plan.Profile is { } profile)
        {
            Console.WriteLine($"Profil shell (jamais modifié sans --update-profile) : {profile.Explanation}");
            foreach (var line in profile.Lines)
            {
                Console.WriteLine($"  {line}");
            }
        }

        Console.WriteLine($"Désinstallation : {method.Uninstall}");
        Console.WriteLine($"Documentation officielle : {method.OfficialUrl} (vérifiée le {method.VerifiedOn})");
        if (plan.BlockedReason is not null)
        {
            Console.WriteLine($"Non exécutable ici : {plan.BlockedReason}");
        }
    }

    private static async Task<int> PlanAsync(Dependencies deps, string toolId, string? methodId, bool asJson)
    {
        var report = await AnalyzeReportAsync(deps);
        if (!TryResolve(deps, toolId, methodId, report, out var plan))
        {
            return 2;
        }

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                tool = plan!.Tool.Id,
                method = plan.Method.Id,
                executable = plan.CanExecute,
                blockedReason = plan.BlockedReason,
                admin = plan.Method.Admin.ToString().ToLowerInvariant(),
                networkHosts = plan.NetworkHosts,
                modifies = plan.Modifies,
                commands = plan.Steps.Select(step => step.CommandLine),
                manualCommands = plan.ManualCommands,
                uninstall = plan.Method.Uninstall,
                officialUrl = plan.Method.OfficialUrl,
                verifiedOn = plan.Method.VerifiedOn
            }, JsonOptions));
        }
        else
        {
            PrintPlan(plan!);
        }

        return 0;
    }

    private static async Task<int> InstallAsync(
        Dependencies deps,
        string toolId,
        string? methodId,
        bool dryRun,
        bool allowNetwork,
        bool yes,
        bool updateProfile,
        int timeoutMinutes,
        CancellationToken cancellationToken)
    {
        if (timeoutMinutes is < 1 or > 60)
        {
            Console.Error.WriteLine("--timeout-minutes doit être compris entre 1 et 60.");
            return 2;
        }

        var report = await AnalyzeReportAsync(deps);
        if (!TryResolve(deps, toolId, methodId, report, out var plan))
        {
            return 2;
        }

        PrintPlan(plan!);
        if (!plan!.CanExecute)
        {
            return 2;
        }

        var confirmed = yes || (!dryRun && deps.Confirm($"Exécuter ce plan ({plan.Tool.Name}, {plan.Method.Label}) ?"));
        var network = allowNetwork || (!dryRun && confirmed && deps.Confirm($"Autoriser l'accès réseau vers {string.Join(", ", plan.NetworkHosts)} ?"));
        var progress = new Progress<ToolInstallProgress>(item =>
            Console.WriteLine(item.IsOutput ? $"    {item.Message}" : $"[{item.StepNumber}/{item.StepCount}] {item.Message}"));
        var result = await deps.EngineFactory().ExecuteAsync(plan,
            new ToolInstallOptions { DryRun = dryRun, Confirmed = confirmed, AllowNetwork = network, Timeout = TimeSpan.FromMinutes(timeoutMinutes) },
            progress, cancellationToken);
        await Task.Yield();
        foreach (var line in result.Outcome == ToolInstallOutcome.DryRun ? result.Output : [])
        {
            Console.WriteLine(line);
        }

        Console.WriteLine(result.Message);
        if (result.Succeeded && plan.Profile is { } profile)
        {
            OfferProfile(deps, plan, profile, updateProfile);
        }

        return result.Succeeded || result.Outcome == ToolInstallOutcome.DryRun ? 0 : 1;
    }

    private static void OfferProfile(Dependencies deps, ToolInstallPlan plan, ToolchainProfileBlock profile, bool accepted)
    {
        var path = ShellProfileEditor.DetectProfilePath(Environment.GetEnvironmentVariable("SHELL"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (path is null || !accepted)
        {
            Console.WriteLine("Votre profil shell n'a pas été modifié. Pour utiliser l'outil dans vos terminaux, ajoutez ces lignes à votre profil :");
            foreach (var line in profile.Lines)
            {
                Console.WriteLine($"  {line}");
            }

            return;
        }

        var preview = ShellProfileEditor.Preview(path, plan.Tool.Id, profile);
        Console.WriteLine(preview.DiffText);
        var result = ShellProfileEditor.Apply(preview);
        Console.WriteLine(result.Message + (result.BackupPath is null ? string.Empty : $" Sauvegarde : {result.BackupPath}"));
    }
}
