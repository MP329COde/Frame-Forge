using System.Text;

namespace FrameForge.Core;

public enum FrameworkRecipeBase
{
    DotnetWebApi,
    Avalonia,
    React
}

public sealed record FrameworkDraftFile(string Path, string Content);

public static class FrameworkRecipeBuilder
{
    public static RecipeDefinition Build(
        string name,
        string description,
        string language,
        FrameworkRecipeBase? baseSelection,
        IReadOnlyList<FrameworkDraftFile> files,
        IReadOnlyList<RecipeVariable> variables)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(variables);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100
            || string.IsNullOrWhiteSpace(description) || description.Length > 500
            || string.IsNullOrWhiteSpace(language) || language.Length > 64)
        {
            throw new InvalidDataException("Complétez le nom, la description et le langage avant de créer une recette.");
        }

        var baseId = baseSelection switch
        {
            FrameworkRecipeBase.DotnetWebApi => "asp-net-core",
            FrameworkRecipeBase.Avalonia => "avalonia",
            FrameworkRecipeBase.React => "react",
            _ => throw new InvalidDataException("Sélectionnez explicitement un générateur de base.")
        };
        if (files.Count > 100 || variables.Count > 50)
        {
            throw new InvalidDataException("Le brouillon est limité à 100 fichiers et 50 variables.");
        }

        var embedded = RecipeCatalog.LoadEmbedded();
        var baseRecipe = embedded.FindById(baseId)!;
        var id = CreateStableRecipeId(name.Trim());
        if (embedded.FindById(id) is not null || FrameworkCatalog.LoadEmbedded().FindById(id) is not null)
        {
            throw new InvalidDataException($"L’identifiant stable « {id} » est déjà utilisé par une recette ou un framework.");
        }

        foreach (var file in files)
        {
            ArgumentNullException.ThrowIfNull(file);
            var error = ValidateRelativeFilePath(file.Path);
            if (error.Length > 0)
            {
                throw new InvalidDataException($"Le fichier « {file.Path} » est invalide : {error}");
            }
        }

        var recipeVariables = variables.ToList();
        if (!recipeVariables.Any(variable => variable.Id == "projectName"))
        {
            recipeVariables.Insert(0, new RecipeVariable("projectName", "Nom du projet à générer.", true, false));
        }

        var recipe = new RecipeDefinition(
            RecipeLoader.CurrentSchemaVersion, id, "1.0.0", id, name.Trim(),
            FrameworkSupportLevel.Experimental,
            baseRecipe.RequiredTools.Where(tool => tool.Tool != RecipeTool.Git).ToArray(),
            recipeVariables.ToArray(), [], baseRecipe.Generator, [],
            files.Select(file => (RecipeStep)new CreateFileRecipeStep(file.Path, file.Content)).ToArray(),
            new RecipeMetadata(description, language));
        using var stream = new MemoryStream(RecipeLoader.Serialize(recipe), writable: false);
        var validated = RecipeLoader.Load(stream);
        // Check collisions with a representative name; the planner also checks the actual project name.
        _ = ProjectGenerationPlanner.CreatePlan(validated, "FrameForgeProject", ".");
        return validated;
    }

    public static string ValidateRelativeFilePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "Saisissez un chemin de fichier relatif.";
        }

        if (path.Length > 260 || path[0] is '/' or '\\'
            || (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':'))
        {
            return "Le chemin doit être relatif, sans racine ni lettre de lecteur, et limité à 260 caractères.";
        }

        foreach (var segment in path.Split('/'))
        {
            if (segment.Length == 0)
            {
                return "Le chemin ne peut pas contenir de segment vide.";
            }

            if (segment is "." or "..")
            {
                return "Les segments « . » et « .. » ne sont pas autorisés.";
            }

            if (string.Equals(segment, ".git", StringComparison.OrdinalIgnoreCase))
            {
                return "Les métadonnées Git ne peuvent pas être créées par une recette.";
            }

            if (segment[^1] == '.' || char.IsWhiteSpace(segment[^1]))
            {
                return "Un segment ne peut pas se terminer par un point ou un espace.";
            }

            if (segment.Any(character => char.IsControl(character)
                    || character is ':' or '*' or '?' or '"' or '<' or '>' or '|' or '\\' or '{' or '}'))
            {
                return "Le chemin contient un caractère interdit sur un système pris en charge.";
            }

            var device = segment.Split('.')[0].ToUpperInvariant();
            if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
                || device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal)
                    || device.StartsWith("LPT", StringComparison.Ordinal)) && device[3] is >= '1' and <= '9')
            {
                return "Ce chemin utilise un nom de périphérique réservé sur Windows.";
            }
        }

        return string.Empty;
    }

    private static string CreateStableRecipeId(string name)
    {
        var slug = new StringBuilder();
        foreach (var character in name.Normalize(NormalizationForm.FormD))
        {
            if (char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(character))
            {
                slug.Append(char.ToLowerInvariant(character));
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var result = slug.ToString().Trim('-');
        return result.Length == 0 ? "framework" : result[..Math.Min(result.Length, 80)].TrimEnd('-');
    }
}
