using FrameForge.Core;

namespace FrameForge.Infrastructure;

/// <summary>
/// Résout la dernière version stable d'un paquet auprès du registre officiel (nuget.org ou registry.npmjs.org).
/// L'appelant doit avoir obtenu un consentement réseau explicite ; la version résolue est ensuite
/// transmise au plan comme n'importe quelle version exacte.
/// </summary>
public sealed class UserPackageVersionResolver(PackageRegistryClient client)
{
    public async Task<string> ResolveLatestStableAsync(
        PackageEcosystem ecosystem,
        string packageId,
        CancellationToken cancellationToken = default)
    {
        if (ecosystem is not (PackageEcosystem.NuGet or PackageEcosystem.Npm))
        {
            throw new ArgumentException("Écosystème de paquets non pris en charge.", nameof(ecosystem));
        }

        var nameError = UserPackagePolicy.ValidateName(ecosystem, packageId);
        if (nameError is not null)
        {
            throw new ArgumentException(nameError, nameof(packageId));
        }

        var check = await client.CheckAsync(
            ecosystem, packageId, currentVersion: null, advisoryVersion: null,
            explicitNetworkConsent: true, cancellationToken).ConfigureAwait(false);
        if (check.RegistryStatus != PackageRegistryStatus.Available)
        {
            throw new InvalidOperationException(
                check.Notice ?? $"Le registre officiel n'a pas confirmé les versions de « {packageId} » ; indiquez une version exacte.");
        }

        var latest = check.StableVersions
            .Select(value => (Text: value, Parsed: Version.TryParse(value, out var parsed) ? parsed : null))
            .Where(item => item.Parsed is not null && UserPackagePolicy.ValidateExactVersion(ecosystem, item.Text) is null)
            .OrderByDescending(item => item.Parsed)
            .Select(item => item.Text)
            .FirstOrDefault();
        return latest
            ?? throw new InvalidOperationException(
                $"Aucune version stable n'a été trouvée pour « {packageId} » ; indiquez une version exacte.");
    }
}
