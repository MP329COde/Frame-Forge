using FrameForge.Core;

namespace FrameForge.Infrastructure;

/// <summary>Étape affichable d'un plan : la ligne de commande exacte, les hôtes réseau et l'étape déclarative d'origine.</summary>
public sealed record ToolInstallPlanStep(int Number, ToolchainStep Step, string CommandLine, IReadOnlyList<string> NetworkHosts);

/// <summary>Plan complet, présenté avant toute exécution.</summary>
public sealed record ToolInstallPlan(
    ToolchainTool Tool,
    ToolchainMethod Method,
    ToolchainOs Os,
    IReadOnlyList<ToolInstallPlanStep> Steps,
    IReadOnlyList<string> NetworkHosts,
    IReadOnlyList<ToolchainTool> MissingPrerequisites,
    string? BlockedReason)
{
    public bool CanExecute => BlockedReason is null && Steps.Count > 0;

    public IReadOnlyList<string> Modifies => Method.Modifies;

    public IReadOnlyList<string> ManualCommands => Method.ManualCommands;

    public ToolchainProfileBlock? Profile => Method.Profile;
}

public static class ToolInstallPlanner
{
    public static ToolInstallPlan Plan(
        ToolchainCatalog catalog,
        string toolId,
        string methodId,
        ToolchainOs os,
        string architecture,
        ToolSetupReport? report = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var tool = catalog.FindTool(toolId) ?? throw new ArgumentException($"Outil inconnu : {toolId}.", nameof(toolId));
        var method = tool.Methods.FirstOrDefault(candidate => candidate.Os == os && candidate.Id == methodId
                && (candidate.Architectures.Count == 0 || candidate.Architectures.Contains(architecture)))
            ?? throw new ArgumentException($"Méthode inconnue pour {tool.Name} sur ce système : {methodId}.", nameof(methodId));

        var missing = report is null
            ? []
            : method.Prerequisites
                .Select(id => report.Tools.FirstOrDefault(status => status.Tool.Id == id))
                .Where(status => status is { State: ToolSetupState.Missing })
                .Select(status => status!.Tool)
                .ToArray();
        string? blocked = null;
        if (!method.IsAutomated)
        {
            blocked = "Installation manuelle requise : FrameForge n'exécute pas cette méthode. Copiez la commande officielle affichée.";
        }
        else if (missing.Length > 0)
        {
            blocked = $"Prérequis manquant : {string.Join(", ", missing.Select(item => item.Name))}. Installez-le d'abord.";
        }

        var steps = new List<ToolInstallPlanStep>();
        foreach (var step in method.Steps)
        {
            steps.Add(new ToolInstallPlanStep(steps.Count + 1, step, Describe(step), step.NetworkHosts));
        }

        var hosts = method.Steps.SelectMany(step => step.NetworkHosts).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return new ToolInstallPlan(tool, method, os, steps, hosts, missing, blocked);
    }

    internal static string Describe(ToolchainStep step) => step.Kind switch
    {
        ToolchainStepKind.Exec => string.Join(' ', new[] { step.Executable! }.Concat(step.Arguments)),
        ToolchainStepKind.Shell => $"bash -c '{step.Script}'",
        ToolchainStepKind.DownloadScript =>
            $"Télécharger {step.Url} (SHA-256 {step.Sha256}), vérifier l'empreinte, puis : {(step.Interpreter == "powershell" ? "powershell -NoProfile -ExecutionPolicy Bypass -File" : "bash")} <fichier>{(step.Arguments.Count > 0 ? " " + string.Join(' ', step.Arguments) : string.Empty)}"
            + EnvironmentSuffix(step),
        _ => $"Télécharger {step.Url} (SHA-256 {step.Sha256}), vérifier l'empreinte, puis exécuter <fichier> {string.Join(' ', step.Arguments)}".TrimEnd()
    };

    private static string EnvironmentSuffix(ToolchainStep step) => step.Environment.Count == 0
        ? string.Empty
        : " (variables : " + string.Join(", ", step.Environment.Select(pair => $"{pair.Key}={pair.Value}")) + ")";
}
