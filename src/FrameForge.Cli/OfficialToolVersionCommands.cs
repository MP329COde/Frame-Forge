using System.CommandLine;
using System.Text.Json;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Cli;

public static class OfficialToolVersionCommands
{
    public static Command Create(LocalEnvironmentDoctor? doctor = null, OfficialToolVersionService? service = null)
    {
        doctor ??= new LocalEnvironmentDoctor();
        service ??= new OfficialToolVersionService();
        var command = new Command("versions", "Consulter explicitement les versions publiées des outils sur leurs sources officielles.");
        var allowNetwork = new Option<bool>("--allow-network")
        {
            Description = "Autoriser les requêtes vers les sources publiques fixes .NET, Node.js et npm."
        };
        var json = new Option<bool>("--json") { Description = "Afficher les résultats en JSON." };
        command.Options.Add(allowNetwork);
        command.Options.Add(json);
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            if (!parseResult.GetValue(allowNetwork))
            {
                Console.Error.WriteLine("Consultation refusée : précisez --allow-network. Aucun accès réseau effectué.");
                return 2;
            }

            var environment = await doctor.CheckAsync(cancellationToken);
            var versions = await service.CheckAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var results = versions.Select(version =>
            {
                var name = version.Tool switch
                {
                    OfficialTool.DotnetSdk => ".NET SDK 10",
                    OfficialTool.Node => "Node.js",
                    _ => "npm"
                };
                var local = environment.Checks.FirstOrDefault(check => check.Name == name)?.DetectedVersions ?? [];
                return new { Version = version, LocalVersions = local, Comparison = OfficialToolVersionPolicy.Compare(version, local) };
            }).ToArray();
            if (parseResult.GetValue(json))
            {
                Console.WriteLine(JsonSerializer.Serialize(results, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
            }
            else
            {
                Console.WriteLine("Comparaison numérique uniquement : compatibilité et support non établis.");
                foreach (var result in results)
                {
                    var toolName = result.Version.Tool switch
                    {
                        OfficialTool.DotnetSdk => ".NET SDK",
                        OfficialTool.Node => "Node.js",
                        _ => "npm"
                    };
                    var state = result.Version.Status switch
                    {
                        OfficialVersionStatus.Error => "erreur de consultation",
                        OfficialVersionStatus.Unknown => "inconnue",
                        _ => "publiée"
                    };
                    var comparison = result.Comparison switch
                    {
                        OfficialVersionComparison.Older => "locale plus ancienne",
                        OfficialVersionComparison.Equal => "identique",
                        OfficialVersionComparison.Newer => "locale plus récente",
                        _ => "inconnue"
                    };
                    var local = result.LocalVersions.Count == 0 ? "inconnues" : string.Join(", ", result.LocalVersions);
                    Console.WriteLine($"{toolName} : {state}, version : {result.Version.PublishedVersion ?? "inconnue"}, locale(s) : {local}, comparaison : {comparison}");
                    Console.WriteLine($"  {result.Version.Scope} Source : {result.Version.Source}");
                }
            }
            return results.Any(result => result.Version.Status != OfficialVersionStatus.Published) ? 1 : 0;
        });
        return command;
    }
}
