using System.Text.RegularExpressions;

namespace FrameForge.Core;

/// <summary>
/// Valide les paquets choisis par l'utilisateur. Aucune résolution réseau n'a lieu ici :
/// le Core n'accepte que des versions exactes.
/// </summary>
public static partial class UserPackagePolicy
{
    public const int MaximumPackages = 25;

    public static PackageEcosystem? GetEcosystem(RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return recipe.Generator switch
        {
            DotnetTemplateGenerator => PackageEcosystem.NuGet,
            CreateViteGenerator => PackageEcosystem.Npm,
            _ => null
        };
    }

    public static bool IsSupported(RecipeDefinition recipe) => GetEcosystem(recipe) is not null;

    public static string UnsupportedMessage(RecipeDefinition recipe) =>
        $"La recette « {recipe.Name} » ne prend pas en charge les paquets supplémentaires : "
        + "seules les recettes à générateur .NET (NuGet) ou Vite (npm) les acceptent. Aucun paquet n'a été simulé.";

    /// <summary>Découpe id[@version] ; pour npm, le premier @ d'un scope n'est pas un séparateur.</summary>
    public static (string Id, string? Version) ParseReference(string reference, PackageEcosystem ecosystem)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var value = reference.Trim();
        var start = ecosystem == PackageEcosystem.Npm && value.StartsWith('@') ? 1 : 0;
        var separator = value.IndexOf('@', start);
        return separator < 0
            ? (value, null)
            : (value[..separator], value[(separator + 1)..]);
    }

    public static string? ValidateName(PackageEcosystem ecosystem, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Le nom du paquet est obligatoire.";
        }

        if (name.Contains("://", StringComparison.Ordinal) || name.Contains(':') || name.Contains('\\')
            || name.StartsWith('.') && ecosystem == PackageEcosystem.Npm || name.StartsWith('/')
            || name.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
        {
            return "Le nom du paquet ne peut pas être une URL, un chemin, une archive ou un dépôt git.";
        }

        return ecosystem switch
        {
            PackageEcosystem.NuGet => NuGetName().IsMatch(name)
                ? null
                : "Identifiant NuGet invalide : lettres, chiffres, « . », « - » et « _ » uniquement (100 caractères au plus, sans séparateur final).",
            PackageEcosystem.Npm => NpmName().IsMatch(name) && name.Length <= 214
                ? null
                : "Nom npm invalide : minuscules, chiffres, « . », « - », « _ » et « ~ », avec scope facultatif @portée/nom.",
            _ => "Écosystème de paquets non pris en charge."
        };
    }

    public static string? ValidateExactVersion(PackageEcosystem ecosystem, string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return "Une version exacte est obligatoire (par exemple 1.2.3).";
        }

        var valid = ecosystem switch
        {
            PackageEcosystem.NuGet => NuGetVersion().IsMatch(version),
            PackageEcosystem.Npm => NpmVersion().IsMatch(version),
            _ => false
        };
        return valid
            ? null
            : "La version doit être exacte (par exemple 1.2.3 ou 1.2.3-rc.1) : plages, étiquettes comme latest, URL, chemins, alias et dépôts git sont refusés.";
    }

    /// <summary>Valide la liste complète et lève ArgumentException (message en français) au premier problème.</summary>
    public static IReadOnlyList<UserPackageRequest> Validate(
        RecipeDefinition recipe,
        IReadOnlyList<UserPackageRequest>? packages,
        IEnumerable<string> reservedPackageIds)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(reservedPackageIds);
        if (packages is null || packages.Count == 0)
        {
            return [];
        }

        var ecosystem = GetEcosystem(recipe)
            ?? throw new ArgumentException(UnsupportedMessage(recipe), nameof(packages));
        if (packages.Count > MaximumPackages)
        {
            throw new ArgumentException($"Au plus {MaximumPackages} paquets supplémentaires sont autorisés.", nameof(packages));
        }

        var reserved = new HashSet<string>(reservedPackageIds, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var package in packages)
        {
            if (package is null)
            {
                throw new ArgumentException("Un paquet supplémentaire est vide.", nameof(packages));
            }

            var error = ValidateName(ecosystem, package.Id);
            if (error is not null)
            {
                throw new ArgumentException($"Paquet « {package.Id} » : {error}", nameof(packages));
            }

            error = ValidateExactVersion(ecosystem, package.Version);
            if (error is not null)
            {
                throw new ArgumentException($"Paquet « {package.Id} » : {error}", nameof(packages));
            }

            if (package.IsDevelopment && ecosystem != PackageEcosystem.Npm)
            {
                throw new ArgumentException(
                    $"Paquet « {package.Id} » : NuGet n'a pas de dépendance de développement ; cette option ne concerne que npm.",
                    nameof(packages));
            }

            if (!seen.Add(package.Id))
            {
                throw new ArgumentException($"Le paquet « {package.Id} » est demandé plusieurs fois.", nameof(packages));
            }

            if (reserved.Contains(package.Id))
            {
                throw new ArgumentException(
                    $"Le paquet « {package.Id} » est déjà imposé par la recette ou par un module sélectionné.",
                    nameof(packages));
            }
        }

        return Array.AsReadOnly(packages.ToArray());
    }

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9._-]{0,98}[A-Za-z0-9])?$", RegexOptions.CultureInvariant)]
    private static partial Regex NuGetName();

    [GeneratedRegex(@"^(?:@[a-z0-9][a-z0-9._~-]*/)?[a-z0-9][a-z0-9._~-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex NpmName();

    [GeneratedRegex(@"^[0-9]+(?:\.[0-9]+){1,3}(?:-[0-9A-Za-z][0-9A-Za-z.-]{0,63})?$", RegexOptions.CultureInvariant)]
    private static partial Regex NuGetVersion();

    [GeneratedRegex(@"^(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-[0-9A-Za-z][0-9A-Za-z.-]{0,63})?$", RegexOptions.CultureInvariant)]
    private static partial Regex NpmVersion();
}
