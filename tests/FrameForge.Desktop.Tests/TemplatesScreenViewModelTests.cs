using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class TemplatesScreenViewModelTests
{
    [Fact]
    public void MissingStoreIsNotReportedAsAnEmptyModelList()
    {
        var shell = new MainWindowViewModel(FrameworkCatalog.LoadEmbedded(), null, new NoGeneration());
        Assert.False(shell.TemplatesScreen.HasStore);
        Assert.False(shell.TemplatesScreen.HasNoPresets);
        Assert.False(shell.HomeScreen.HasNoSavedProjectTemplates);
    }

    [Fact]
    public async Task TemplatesCanBeSavedUsedDuplicatedAndDeletedAfterConfirmation()
    {
        var root = Path.Combine(Path.GetTempPath(), $"frameforge-template-screen-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var store = new LocalProjectTemplateStore(Path.Combine(root, "templates"));
            var shell = new MainWindowViewModel(
                FrameworkCatalog.LoadEmbedded(),
                null,
                new NoGeneration(),
                projectTemplateStore: store);
            var screen = shell.TemplatesScreen;
            shell.NavigateToTemplatesCommand.Execute(null);
            Assert.True(screen.IsActive);
            Assert.Equal(6, shell.ManageNavigationCount);

            shell.NewProjectScreen.SelectedTemplate = shell.AvailableTemplates.Single(
                template => template.Framework.Id == "asp-net-core");
            screen.TemplateName = "API Équipe";
            screen.SaveCurrentSelectionCommand.Execute(null);

            var original = Assert.Single(screen.Presets);
            Assert.Equal("api-equipe", original.Id);
            Assert.Equal("asp-net-core", original.RecipeId);
            Assert.True(shell.HomeScreen.HasSavedProjectTemplates);

            screen.DuplicatePresetCommand.Execute(original);
            var duplicate = Assert.Single(screen.Presets, preset => preset.Id != original.Id);
            Assert.NotEqual(original.Id, duplicate.Id);
            Assert.Contains("(copie)", duplicate.Name, StringComparison.Ordinal);
            Assert.Equal(original.ModuleIds, duplicate.ModuleIds);

            Assert.False(screen.MovePresetUpCommand.CanExecute(original));
            Assert.True(screen.MovePresetDownCommand.CanExecute(original));
            screen.MovePresetDownCommand.Execute(original);
            Assert.Equal(duplicate.Id, screen.Presets[0].Id);
            Assert.Equal(duplicate.Id, store.List()[0].Id);
            Assert.False(screen.MovePresetDownCommand.CanExecute(original));
            screen.MovePresetUpCommand.Execute(original);
            Assert.Equal(original.Id, screen.Presets[0].Id);
            Assert.Equal(original.Id, store.List()[0].Id);

            screen.UsePresetCommand.Execute(duplicate);
            Assert.True(shell.NewProjectScreen.HasSelectedPreset);
            Assert.True(shell.NewProjectScreen.IsActive);

            var confirmDelete = false;
            shell.ConfirmationRequested += _ => Task.FromResult(confirmDelete);
            await screen.DeletePresetCommand.ExecuteAsync(original);
            Assert.Equal(2, screen.Presets.Count);
            Assert.Contains("non confirmée", screen.Status, StringComparison.Ordinal);

            confirmDelete = true;
            await screen.DeletePresetCommand.ExecuteAsync(original);
            Assert.Single(screen.Presets);
            await screen.DeletePresetCommand.ExecuteAsync(duplicate);
            Assert.Empty(screen.Presets);
            Assert.True(shell.HomeScreen.HasNoSavedProjectTemplates);
            Assert.Empty(store.List());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TemplatesCanBeImportedAndExportedWithoutOverwritingFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), $"frameforge-template-transfer-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var incoming = Path.Combine(root, "incoming.json");
            var sourceStore = new LocalProjectTemplateStore(Path.Combine(root, "source"));
            var preset = new ProjectTemplatePreset(
                ProjectTemplatePreset.CurrentSchemaVersion,
                "imported-api",
                "API importée",
                "asp-net-core",
                "1.0.0",
                ["db"]);
            sourceStore.Save(preset);
            sourceStore.Export(preset.Id, incoming);

            var store = new LocalProjectTemplateStore(Path.Combine(root, "managed"));
            var shell = new MainWindowViewModel(
                FrameworkCatalog.LoadEmbedded(),
                null,
                new NoGeneration(),
                projectTemplateStore: store);
            var screen = shell.TemplatesScreen;
            screen.ImportFromPath(incoming);

            var imported = Assert.Single(screen.Presets);
            Assert.Equal(preset.Id, imported.Id);
            Assert.Contains("importé", screen.Status, StringComparison.OrdinalIgnoreCase);

            var exportedPath = Path.Combine(root, "exported.json");
            screen.ExportToPath(imported, exportedPath);
            var verificationStore = new LocalProjectTemplateStore(Path.Combine(root, "verification"));
            var exported = verificationStore.Import(exportedPath);
            Assert.Equal(preset.Id, exported.Id);
            Assert.Contains("exporté", screen.Status, StringComparison.OrdinalIgnoreCase);

            var collisionPath = Path.Combine(root, "existing.json");
            File.WriteAllText(collisionPath, "contenu à préserver");
            screen.ExportToPath(imported, collisionPath);
            Assert.Contains("Impossible d’exporter", screen.Status, StringComparison.Ordinal);
            Assert.Equal("contenu à préserver", File.ReadAllText(collisionPath));
            Assert.Equal(preset.Id, verificationStore.List().Single().Id);

            screen.ImportFromPath(incoming);
            Assert.Contains("Impossible d’importer", screen.Status, StringComparison.Ordinal);
            Assert.Single(screen.Presets);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class NoGeneration : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan,
            bool allowNetwork,
            CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null) =>
            throw new NotSupportedException();
    }
}
