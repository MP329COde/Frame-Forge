using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalProjectTemplateStoreTests
{
    [Fact]
    public void ListReturnsNoPresetsWhenStoreDirectoryDoesNotExist()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalProjectTemplateStore(Path.Combine(root, "templates"));

            Assert.Empty(store.List());
            Assert.False(Directory.Exists(Path.Combine(root, "templates")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveExportAndImportRoundTripDeclarativePresetWithoutOverwriting()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var sourceStore = new LocalProjectTemplateStore(Path.Combine(root, "source"));
            var importedStore = new LocalProjectTemplateStore(Path.Combine(root, "imported"));
            var preset = CreatePreset();
            sourceStore.Save(preset);

            var exportPath = Path.Combine(root, "postgres-api.json");
            sourceStore.Export(preset.Id, exportPath);
            var imported = importedStore.Import(exportPath);

            AssertPresetEqual(preset, imported);
            AssertPresetEqual(preset, Assert.Single(importedStore.List()));
            Assert.Throws<IOException>(() => sourceStore.Save(preset));
            Assert.Throws<IOException>(() => sourceStore.Export(preset.Id, exportPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ImportRejectsUnsupportedSchemaAndUnknownModules()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(root, "invalid.json");
            File.WriteAllText(path, """
                {
                  "schemaVersion": 2,
                  "id": "invalid-preset",
                  "name": "Invalid",
                  "recipeId": "asp-net-core",
                  "recipeVersion": "1.0.0",
                  "moduleIds": []
                }
                """);
            var store = new LocalProjectTemplateStore(Path.Combine(root, "templates"));

            Assert.Throws<InvalidDataException>(() => store.Import(path));
            Assert.Empty(store.List());

            var unknownModulePreset = CreatePreset() with { ModuleIds = ["unknown-module"] };
            Assert.Throws<InvalidDataException>(() => store.Save(unknownModulePreset));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveRejectsIdentifiersThatCouldMaskAnEmbeddedRecipe()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalProjectTemplateStore(Path.Combine(root, "templates"));
            var preset = CreatePreset() with { Id = "asp-net-core" };

            Assert.Throws<InvalidDataException>(() => store.Save(preset));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void DeleteRemovesOnlyAValidStoredPreset()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalProjectTemplateStore(Path.Combine(root, "templates"));
            var preset = CreatePreset();
            var otherPreset = preset with { Id = "other-preset", Name = "Autre modèle" };
            store.Save(preset);
            store.Save(otherPreset);

            Assert.True(store.Delete(preset.Id));
            Assert.False(store.Delete(preset.Id));
            Assert.Throws<ArgumentException>(() => store.Delete("../other-preset"));
            AssertPresetEqual(otherPreset, Assert.Single(store.List()));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SetOrderPersistsReorderingAndRejectsAnIncompleteOrDuplicatedOrder()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalProjectTemplateStore(Path.Combine(root, "templates"));
            var first = CreatePreset();
            var second = first with { Id = "second-preset", Name = "Deuxième modèle" };
            var third = first with { Id = "third-preset", Name = "Troisième modèle" };
            store.Save(first);
            store.Save(second);
            store.Save(third);

            var reorderedIds = new[] { third.Id, first.Id, second.Id };
            store.SetOrder(reorderedIds);

            Assert.Equal(reorderedIds, store.List().Select(preset => preset.Id));
            Assert.Throws<InvalidDataException>(() => store.SetOrder([first.Id, first.Id, second.Id]));
            Assert.Throws<InvalidDataException>(() => store.SetOrder([first.Id, second.Id]));
            Assert.Equal(reorderedIds, store.List().Select(preset => preset.Id));

            var fourth = first with { Id = "fourth-preset", Name = "Quatrième modèle" };
            store.Save(fourth);
            Assert.Equal([third.Id, first.Id, second.Id, fourth.Id], store.List().Select(preset => preset.Id));

            Assert.True(store.Delete(first.Id));
            Assert.Equal([third.Id, second.Id, fourth.Id], store.List().Select(preset => preset.Id));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ProjectTemplatePreset CreatePreset() =>
        new(
            ProjectTemplatePreset.CurrentSchemaVersion,
            "postgres-api",
            "API avec PostgreSQL",
            "asp-net-core",
            "1.0.0",
            ["db"]);

    private static void AssertPresetEqual(ProjectTemplatePreset expected, ProjectTemplatePreset actual)
    {
        Assert.Equal(expected.SchemaVersion, actual.SchemaVersion);
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.RecipeId, actual.RecipeId);
        Assert.Equal(expected.RecipeVersion, actual.RecipeVersion);
        Assert.Equal(expected.ModuleIds, actual.ModuleIds);
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"frameforge-templates-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
