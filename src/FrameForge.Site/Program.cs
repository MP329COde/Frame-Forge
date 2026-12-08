using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Site;

internal static class Program
{
    public static int Main(string[] args)
    {
        var outputDirectory = GetOutputDirectory(args);
        if (outputDirectory is null)
        {
            return args.Length > 0 && args[0] == "--help" ? 0 : 2;
        }

        var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json");
        try
        {
            using var stream = File.OpenRead(catalogPath);
            var catalog = FrameworkCatalog.Load(stream);
            StaticSiteGenerator.Generate(catalog, outputDirectory);
            Console.WriteLine($"Site statique généré : {Path.GetFullPath(outputDirectory)}");
            return 0;
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or InvalidDataException
                or JsonException
                or ArgumentException)
        {
            Console.Error.WriteLine($"Échec de la génération du site : {exception.Message}");
            return 1;
        }
    }

    private static string? GetOutputDirectory(string[] args)
    {
        if (args.Length == 0)
        {
            return Path.Combine(Environment.CurrentDirectory, "frameforge-site");
        }

        if (args.Length == 1 && args[0] == "--help")
        {
            Console.WriteLine("Usage : frameforge-site [--output <dossier-inexistant>]");
            Console.WriteLine("Génère le site statique depuis le catalogue local, sans accès réseau.");
            return null;
        }

        if (args.Length == 2 && args[0] == "--output" && !string.IsNullOrWhiteSpace(args[1]))
        {
            return args[1];
        }

        Console.Error.WriteLine("Usage : frameforge-site [--output <dossier-inexistant>]");
        return null;
    }
}
