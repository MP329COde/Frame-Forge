namespace FrameForge.Core;

/// <summary>Conséquences de l'absence ou du refus d'un outil, calculées à partir des recettes réelles du catalogue.</summary>
public sealed record ToolLimitation(
    string ToolId,
    string ToolName,
    IReadOnlyList<string> BlockedRecipes,
    IReadOnlyList<string> RemainingRecipes,
    string Message);

public static class ToolLimitationAdvisor
{
    /// <summary>Identifiants de la matrice requis par une recette (outils déclarés et outils lancés par ses étapes).</summary>
    public static IReadOnlyList<string> RequiredToolIds(RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        return recipe.RequiredTools.Select(requirement => requirement.Tool)
            .Concat(recipe.Steps.OfType<RunExecutableRecipeStep>().Select(step => step.Tool))
            .Select(Map)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    public static ToolLimitation For(ToolchainCatalog toolchains, RecipeCatalog recipes, string toolId)
    {
        ArgumentNullException.ThrowIfNull(toolchains);
        ArgumentNullException.ThrowIfNull(recipes);
        var tool = toolchains.FindTool(toolId) ?? throw new ArgumentException($"Outil inconnu : {toolId}.", nameof(toolId));
        var blocked = recipes.Recipes.Where(recipe => RequiredToolIds(recipe).Contains(toolId, StringComparer.Ordinal))
            .Select(recipe => recipe.Name).Order(StringComparer.Ordinal).ToArray();
        var remaining = recipes.Recipes.Where(recipe => !RequiredToolIds(recipe).Contains(toolId, StringComparer.Ordinal))
            .Select(recipe => recipe.Name).Order(StringComparer.Ordinal).ToArray();
        var message = blocked.Length == 0
            ? $"Sans {tool.Name} : aucune recette du catalogue ne dépend de cet outil ; le catalogue, le diagnostic et toutes les recettes restent disponibles. Les projets que vous créez peuvent toutefois en avoir besoin."
            : $"Sans {tool.Name} : les recettes {string.Join(", ", blocked)} ne peuvent pas être générées"
              + (remaining.Length == 0
                  ? "."
                  : $" ; le catalogue, le diagnostic et les recettes {string.Join(", ", remaining)} restent disponibles.");
        return new ToolLimitation(tool.Id, tool.Name, blocked, remaining, message);
    }

    private static string Map(RecipeTool tool) => tool switch
    {
        RecipeTool.Dotnet => "dotnet-sdk",
        RecipeTool.Npm or RecipeTool.Node => "node",
        RecipeTool.Git => "git",
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };
}
