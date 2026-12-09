using System.Text.Json;
using System.Text.Json.Serialization;
using FrameForge.Core;
using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server.Persistence;

public sealed class ServerCatalogStore(IDbContextFactory<ServerDbContext> contextFactory)
{
    internal static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public async Task<IReadOnlyList<FrameworkDefinition>> ReadFrameworksAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var records = await context.Frameworks.AsNoTracking().OrderBy(framework => framework.Position)
            .Select(framework => framework.Json).ToListAsync(cancellationToken);
        return records.Select(Deserialize<FrameworkDefinition>).ToArray();
    }

    public async Task<FrameworkDefinition?> FindFrameworkAsync(string id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var json = await context.Frameworks.AsNoTracking().Where(framework => framework.Id == id)
            .Select(framework => framework.Json).SingleOrDefaultAsync(cancellationToken);
        return json is null ? null : Deserialize<FrameworkDefinition>(json);
    }

    public async Task<IReadOnlyList<RecipeDefinition>> ReadRecipesAsync(
        CancellationToken cancellationToken, int offset = 0, int limit = 20)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var records = await context.Recipes.AsNoTracking().OrderBy(recipe => recipe.Position).ThenBy(recipe => recipe.Id)
            .Skip(offset).Take(limit)
            .Select(recipe => recipe.Json).ToListAsync(cancellationToken);
        return records.Select(Deserialize<RecipeDefinition>).ToArray();
    }

    public async Task<RecipeDefinition?> FindRecipeAsync(string id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var json = await context.Recipes.AsNoTracking().Where(recipe => recipe.Id == id)
            .Select(recipe => recipe.Json).SingleOrDefaultAsync(cancellationToken);
        return json is null ? null : Deserialize<RecipeDefinition>(json);
    }

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, SerializerOptions)
        ?? throw new InvalidDataException("Le stockage du serveur contient une fiche vide.");
}
