using System.Text;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Services;

public sealed record TerminalCommandResult(bool Succeeded, string Output);

public sealed class FrameForgeReadOnlyTerminal(
    FrameworkCatalog? catalog,
    LocalEnvironmentDoctor doctor)
{
    public const int MaximumInputLength = 4000;
    private const int MaximumOutputLength = 128_000;

    public static IReadOnlyList<string> SupportedCommands { get; } = Array.AsReadOnly<string>(
    [
        "frameforge --help",
        "frameforge catalog list",
        "frameforge catalog search react",
        "frameforge catalog show asp-net-core",
        "frameforge describe \"Une API en C# sans Docker\"",
        "frameforge doctor"
    ]);

    public async Task<TerminalCommandResult> ExecuteAsync(
        string input,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input.Length > MaximumInputLength)
        {
            return new(false, $"La commande dépasse {MaximumInputLength} caractères.");
        }

        var arguments = Parse(input);
        if (arguments is null || arguments.Count < 2 || arguments[0] != "frameforge")
        {
            return new(false, "Utilisez une commande FrameForge en lecture seule. Aucun shell système n’est exécuté.");
        }

        if (arguments is [_, "--help"])
        {
            return new(true, string.Join(Environment.NewLine, SupportedCommands));
        }

        if (arguments is [_, "doctor"])
        {
            var report = await doctor.CheckAsync(cancellationToken);
            return Bound(new(report.HasRequiredTools, string.Join(Environment.NewLine, report.Checks.Select(check =>
                $"{(check.Available ? "Disponible" : "Indisponible")} — {check.Name} : {check.Details}"))));
        }

        if (catalog is null)
        {
            return new(false, "Le catalogue local est indisponible.");
        }

        IReadOnlyList<FrameworkDefinition> frameworks;
        if (arguments is [_, "catalog", "list"])
        {
            frameworks = catalog.Frameworks;
        }
        else if (arguments is [_, "catalog", "search", var query])
        {
            frameworks = catalog.Search(query);
        }
        else if (arguments is [_, "catalog", "show", var id])
        {
            var framework = catalog.FindById(id);
            return framework is null
                ? new(false, "Ce framework n’existe pas dans le catalogue local.")
                : Bound(new(true, $"{framework.Name} ({framework.Id}) — {framework.Language}{Environment.NewLine}" +
                                  $"{framework.Description}{Environment.NewLine}{framework.DocumentationUrl}"));
        }
        else if (arguments is [_, "describe", var description] && !string.IsNullOrWhiteSpace(description))
        {
            var analysis = await Task.Run(
                () => ProjectDescriptionAnalyzer.Analyze(description, catalog), cancellationToken);
            return Bound(new(true, analysis.Recommendations.Count == 0
                ? "Aucune recommandation locale pour cette description."
                : string.Join(Environment.NewLine, analysis.Recommendations.Select(recommendation =>
                    $"{catalog.FindById(recommendation.FrameworkId)?.Name ?? recommendation.FrameworkId} : {recommendation.Reason}"))));
        }
        else
        {
            return new(false, "Commande ou arguments non pris en charge dans ce terminal en lecture seule. Consultez frameforge --help.");
        }

        return Bound(new(true, frameworks.Count == 0
            ? "Aucun framework ne correspond à la recherche."
            : string.Join(Environment.NewLine, frameworks.Select(framework =>
                $"{framework.Id} — {framework.Name} — {framework.Language}"))));
    }

    private static TerminalCommandResult Bound(TerminalCommandResult result) =>
        result.Output.Length <= MaximumOutputLength
            ? result
            : result with { Output = result.Output[..MaximumOutputLength] + "\nSortie tronquée à la limite du terminal." };

    private static IReadOnlyList<string>? Parse(string input)
    {
        var arguments = new List<string>();
        var token = new StringBuilder();
        char? quote = null;
        var hasToken = false;
        for (var index = 0; index < input.Length; index++)
        {
            var character = input[index];
            if (char.IsControl(character) && character != '\t')
            {
                return null;
            }

            if (quote is not null)
            {
                if (character == quote)
                {
                    quote = null;
                }
                else if (character == '\\' && index + 1 < input.Length
                         && (input[index + 1] == quote || input[index + 1] == '\\'))
                {
                    token.Append(input[++index]);
                }
                else
                {
                    token.Append(character);
                }
            }
            else if (character is '"' or '\'')
            {
                quote = character;
                hasToken = true;
            }
            else if (char.IsWhiteSpace(character))
            {
                if (hasToken)
                {
                    arguments.Add(token.ToString());
                    token.Clear();
                    hasToken = false;
                }
            }
            else
            {
                token.Append(character);
                hasToken = true;
            }
        }

        if (quote is not null)
        {
            return null;
        }

        if (hasToken)
        {
            arguments.Add(token.ToString());
        }

        return arguments;
    }
}
