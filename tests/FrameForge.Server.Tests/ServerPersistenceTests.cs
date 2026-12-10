using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FrameForge.Core;
using FrameForge.Server.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FrameForge.Server.Tests;

public sealed class ServerPersistenceTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    [Fact]
    public async Task FreshDatabaseIsMigratedAndServesTheCompleteRealCatalogAndRecipes()
    {
        using var data = new ServerTestDirectory();
        await using var app = data.CreateApplication();
        await app.StartAsync();
        try
        {
            var factory = app.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            Assert.Equal(3, (await context.Database.GetAppliedMigrationsAsync()).Count());
            Assert.Empty(await context.Database.GetPendingMigrationsAsync());
            Assert.False(context.Database.HasPendingModelChanges());
            Assert.Equal(2, await context.CatalogImports.CountAsync());
            Assert.True(File.Exists(app.Services.GetRequiredService<ServerStorageOptions>().DatabasePath));

            using var client = ServerTestDirectory.CreateClient(app);
            var frameworks = FrameworkCatalog.LoadEmbedded().Frameworks;
            var recipes = RecipeCatalog.LoadEmbedded().Recipes;
            AssertJsonMatches(frameworks, await client.GetStringAsync("/api/v1/catalog"));
            AssertJsonMatches(recipes, await client.GetStringAsync("/api/v1/recipes"));

            AssertJsonMatches(frameworks.Single(framework => framework.Id == "react"),
                await client.GetStringAsync("/api/v1/frameworks/REACT"));
            var recipe = recipes.First();
            AssertJsonMatches(recipe,
                await client.GetStringAsync($"/api/v1/recipes/{recipe.Id.ToUpperInvariant()}"));

            using var missing = await client.GetAsync("/api/v1/recipes/unknown");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Contains("Recette introuvable", await missing.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            foreach (var route in new[] { "/api/v1/catalog", "/api/v1/frameworks/react" })
            {
                foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
                {
                    using var request = new HttpRequestMessage(method, route);
                    using var response = await client.SendAsync(request);
                    Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
                }
            }

            var openApi = await client.GetStringAsync("/openapi/v1.json");
            Assert.Contains("\"/api/v1/recipes\"", openApi, StringComparison.Ordinal);
            Assert.Contains("\"/api/v1/recipes/{id}\"", openApi, StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Fact]
    public async Task RestartReadsPersistedDataWithoutReimportingTheBundledCatalog()
    {
        using var data = new ServerTestDirectory();
        var expectedFramework = FrameworkCatalog.LoadEmbedded().FindById("react")! with { Description = "Description locale conservée." };
        var expectedRecipe = RecipeCatalog.LoadEmbedded().Recipes.First() with { Name = "Recette locale conservée" };
        DateTime importedAt;
        await using (var app = data.CreateApplication())
        {
            await app.StartAsync();
            var factory = app.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
            await using (var context = await factory.CreateDbContextAsync())
            {
                var framework = await context.Frameworks.SingleAsync(framework => framework.Id == expectedFramework.Id);
                framework.Json = JsonSerializer.Serialize(expectedFramework, SerializerOptions);
                var recipe = await context.Recipes.SingleAsync(recipe => recipe.Id == expectedRecipe.Id);
                recipe.Json = JsonSerializer.Serialize(expectedRecipe, SerializerOptions);
                importedAt = (await context.CatalogImports.SingleAsync(import => import.Source == "bundled-catalog")).ImportedAtUtc;
                await context.SaveChangesAsync();
            }

            await app.StopAsync();
        }

        await using var restartedApp = data.CreateApplication();
        await restartedApp.StartAsync();
        try
        {
            using var client = ServerTestDirectory.CreateClient(restartedApp);
            AssertJsonMatches(expectedFramework,
                await client.GetStringAsync("/api/v1/frameworks/react"));
            Assert.Contains("Description locale", await client.GetStringAsync("/api/v1/catalog"), StringComparison.Ordinal);
            AssertJsonMatches(expectedRecipe,
                await client.GetStringAsync($"/api/v1/recipes/{expectedRecipe.Id}"));
            Assert.Contains("Recette locale", await client.GetStringAsync("/api/v1/recipes"), StringComparison.Ordinal);
            var factory = restartedApp.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            Assert.Equal(importedAt, (await context.CatalogImports.SingleAsync(import => import.Source == "bundled-catalog")).ImportedAtUtc);
            Assert.Equal(FrameworkCatalog.LoadEmbedded().Frameworks.Count, await context.Frameworks.CountAsync());
            Assert.Equal(RecipeCatalog.LoadEmbedded().Recipes.Count, await context.Recipes.CountAsync());
        }
        finally
        {
            await restartedApp.StopAsync();
        }
    }

    [Fact]
    public async Task ConcurrentStartupMigratesAndImportsOnce()
    {
        using var data = new ServerTestDirectory();
        await using var first = data.CreateApplication();
        await using var second = data.CreateApplication();
        try
        {
            await Task.WhenAll(Task.Run(() => first.StartAsync()), Task.Run(() => second.StartAsync()));
            using var firstClient = ServerTestDirectory.CreateClient(first);
            using var secondClient = ServerTestDirectory.CreateClient(second);
            Assert.Equal(await firstClient.GetStringAsync("/api/v1/catalog"), await secondClient.GetStringAsync("/api/v1/catalog"));
            var factory = second.Services.GetRequiredService<IDbContextFactory<ServerDbContext>>();
            await using var context = await factory.CreateDbContextAsync();
            Assert.Equal(2, await context.CatalogImports.CountAsync());
            Assert.Equal(3, (await context.Database.GetAppliedMigrationsAsync()).Count());
            Assert.Equal(FrameworkCatalog.LoadEmbedded().Frameworks.Count, await context.Frameworks.CountAsync());
            Assert.Equal(RecipeCatalog.LoadEmbedded().Recipes.Count, await context.Recipes.CountAsync());
        }
        finally
        {
            await first.StopAsync();
            await second.StopAsync();
        }
    }

    [Fact]
    public async Task CorruptDatabaseFailsStartupInFrenchWithoutReplacingTheFile()
    {
        using var data = new ServerTestDirectory();
        Directory.CreateDirectory(data.DirectoryPath);
        var databasePath = Path.Combine(data.DirectoryPath, "frameforge-server.db");
        var originalContent = Encoding.UTF8.GetBytes("Contenu existant qui n'est pas une base SQLite.");
        await File.WriteAllBytesAsync(databasePath, originalContent);
        await using var app = data.CreateApplication();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => app.StartAsync());

        Assert.Contains("Impossible d'initialiser le stockage SQLite", exception.Message, StringComparison.Ordinal);
        Assert.Equal(originalContent, await File.ReadAllBytesAsync(databasePath));
    }

    [Fact]
    public async Task DataDirectoryCannotBeAnExistingFile()
    {
        using var data = new ServerTestDirectory();
        Directory.CreateDirectory(data.DirectoryPath);
        var existingFile = Path.Combine(data.DirectoryPath, "existing.txt");
        await File.WriteAllTextAsync(existingFile, "À conserver");
        await using var app = data.CreateApplication($"--{ServerStorageOptions.DataDirectoryConfigurationKey}", existingFile);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => app.StartAsync());

        Assert.Contains("Impossible d'initialiser le stockage SQLite", exception.Message, StringComparison.Ordinal);
        Assert.Equal("À conserver", await File.ReadAllTextAsync(existingFile));
    }

    [Fact]
    public async Task DatabaseSymbolicLinkIsRejectedWithoutWritingToItsTarget()
    {
        using var data = new ServerTestDirectory();
        Directory.CreateDirectory(data.DirectoryPath);
        var target = Path.Combine(data.DirectoryPath, "target.txt");
        await File.WriteAllTextAsync(target, "À conserver");
        File.CreateSymbolicLink(Path.Combine(data.DirectoryPath, "frameforge-server.db"), target);
        await using var app = data.CreateApplication();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => app.StartAsync());

        Assert.Contains("Impossible d'initialiser le stockage SQLite", exception.Message, StringComparison.Ordinal);
        Assert.Equal("À conserver", await File.ReadAllTextAsync(target));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("\0")]
    public void InvalidDataDirectoryHasFrenchConfigurationError(string configuredDirectory)
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServerStorageOptions(configuredDirectory, Directory.GetCurrentDirectory()));

        Assert.Contains(ServerStorageOptions.DataDirectoryConfigurationKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains("invalide", exception.Message, StringComparison.Ordinal);
    }

    private static void AssertJsonMatches<T>(T expected, string actualJson)
    {
        var expectedJson = JsonSerializer.SerializeToElement(expected, SerializerOptions);
        using var actual = JsonDocument.Parse(actualJson);
        Assert.True(JsonElement.DeepEquals(expectedJson, actual.RootElement),
            "La réponse JSON doit conserver l'intégralité des données du catalogue.");
    }
}
