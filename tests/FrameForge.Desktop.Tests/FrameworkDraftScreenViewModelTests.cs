using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;
using System.Text;

namespace FrameForge.Desktop.Tests;

public sealed class FrameworkDraftScreenViewModelTests
{
    [Fact]
    public void ValidRelativePathsAreAddedToTheInMemoryDraft()
    {
        var draft = CreateDraft();
        draft.FilePathInput = "src/app.ts";

        draft.AddFileCommand.Execute(null);

        Assert.Equal(["src/app.ts"], draft.Files);
        Assert.Empty(draft.FilePathInput);
        Assert.Empty(draft.FilePathError);
        Assert.Contains("mémoire uniquement", draft.FileStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidPathsCanContainUnicodeAndSpaces()
    {
        var draft = CreateDraft();
        draft.FilePathInput = "données/Mon App.ts";

        draft.AddFileCommand.Execute(null);

        Assert.Equal(["données/Mon App.ts"], draft.Files);
        Assert.Empty(draft.FilePathError);
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("src/../secret.txt")]
    [InlineData("/etc/passwd")]
    [InlineData(@"C:\secret.txt")]
    [InlineData("src//app.ts")]
    [InlineData("src/bad|name.ts")]
    [InlineData("src/trailing. ")]
    [InlineData("src/CON.txt")]
    public void InvalidOrNonPortablePathsAreRejected(string path)
    {
        var draft = CreateDraft();
        draft.FilePathInput = path;

        draft.AddFileCommand.Execute(null);

        Assert.Empty(draft.Files);
        Assert.NotEmpty(draft.FilePathError);
    }

    [Fact]
    public void DuplicatePathsAreRejectedWithoutCaseSensitivity()
    {
        var draft = CreateDraft();
        draft.FilePathInput = "src/App.ts";
        draft.AddFileCommand.Execute(null);
        draft.FilePathInput = "SRC/app.TS";

        draft.AddFileCommand.Execute(null);

        Assert.Equal(["src/App.ts"], draft.Files);
        Assert.Contains("existe déjà", draft.FilePathError, StringComparison.Ordinal);
    }

    [Fact]
    public void DraftPathsCanBeRemovedAndReordered()
    {
        var draft = CreateDraft();
        AddPath(draft, "README.md");
        AddPath(draft, "src/app.ts");
        AddPath(draft, "tests/app.test.ts");

        Assert.False(draft.MoveFileUpCommand.CanExecute("README.md"));
        Assert.True(draft.MoveFileDownCommand.CanExecute("README.md"));
        draft.MoveFileDownCommand.Execute("README.md");
        Assert.Equal(["src/app.ts", "README.md", "tests/app.test.ts"], draft.Files);

        draft.MoveFileUpCommand.Execute("tests/app.test.ts");
        Assert.Equal(["src/app.ts", "tests/app.test.ts", "README.md"], draft.Files);

        draft.RemoveFileCommand.Execute("tests/app.test.ts");
        Assert.Equal(["src/app.ts", "README.md"], draft.Files);
        Assert.False(draft.RemoveFileCommand.CanExecute("tests/app.test.ts"));
    }

    [Fact]
    public void EditingSelectedFileContentUpdatesItsInMemoryPreview()
    {
        var draft = CreateDraft();
        AddPath(draft, "src/app.ts");
        draft.Content = "export const name = 'FrameForge';";

        Assert.Equal("export const name = 'FrameForge';", draft.PreviewContent);
        Assert.Empty(draft.PreviewError);
    }

    [Fact]
    public void PreviewSubstitutesCurrentDeclarativeVariableValues()
    {
        var draft = CreateDraft();
        AddPath(draft, "README.md");
        draft.Content = "# {{project_name}}";
        draft.VariableNameInput = "project_name";
        draft.VariableValueInput = "Frame Forge";
        draft.AddVariableCommand.Execute(null);

        Assert.Equal("# Frame Forge", draft.PreviewContent);
        draft.Variables[0].Value = "Updated";
        Assert.Equal("# Updated", draft.PreviewContent);
    }

    [Fact]
    public void UnresolvedOrInvalidVariablesProduceVisiblePreviewErrors()
    {
        var draft = CreateDraft();
        AddPath(draft, "template.txt");
        draft.Content = "Hello {{missing}}";

        Assert.Contains("n’est pas définie", draft.PreviewError, StringComparison.Ordinal);
        Assert.Empty(draft.PreviewContent);

        draft.Content = "Hello {{not-valid}}";
        Assert.Contains("invalide", draft.PreviewError, StringComparison.Ordinal);
        Assert.Empty(draft.PreviewContent);

        draft.VariableNameInput = "not-valid";
        draft.VariableValueInput = "value";
        draft.AddVariableCommand.Execute(null);
        Assert.Contains("nom doit", draft.VariableError, StringComparison.Ordinal);
        Assert.Empty(draft.Variables);

        draft.VariableNameInput = new string('a', FrameworkDraftScreenViewModel.MaximumVariableNameLength + 1);
        draft.AddVariableCommand.Execute(null);
        Assert.Contains("64", draft.VariableError, StringComparison.Ordinal);
        Assert.Empty(draft.Variables);
    }

    [Fact]
    public void MalformedVariableMarkersProduceVisiblePreviewErrors()
    {
        var draft = CreateDraft();
        AddPath(draft, "template.txt");
        draft.Content = "Hello {{name";

        Assert.Contains("mal formé", draft.PreviewError, StringComparison.Ordinal);
        Assert.Empty(draft.PreviewContent);
    }

    [Fact]
    public void FileSelectionRemovalAndReorderingKeepContentAttachedToItsPath()
    {
        var draft = CreateDraft();
        AddPath(draft, "first.txt");
        draft.Content = "first content";
        AddPath(draft, "second.txt");
        draft.SelectFileCommand.Execute("second.txt");
        draft.Content = "second content";
        AddPath(draft, "third.txt");
        draft.SelectFileCommand.Execute("third.txt");
        draft.Content = "third content";

        draft.SelectFileCommand.Execute("first.txt");
        Assert.Equal("first content", draft.Content);
        draft.MoveFileDownCommand.Execute("first.txt");
        Assert.Equal(["second.txt", "first.txt", "third.txt"], draft.Files);
        Assert.Equal("first content", draft.Content);

        draft.RemoveFileCommand.Execute("first.txt");
        Assert.Equal("third.txt", draft.SelectedFilePath);
        Assert.Equal("third content", draft.Content);
        draft.SelectFileCommand.Execute("second.txt");
        Assert.Equal("second content", draft.Content);
        draft.SelectFileCommand.Execute("third.txt");
        Assert.Equal("third content", draft.Content);
    }

    [Fact]
    public void OversizedFileContentIsBoundedAndReported()
    {
        var draft = CreateDraft();
        AddPath(draft, "large.txt");
        draft.Content = new string('x', FrameworkDraftScreenViewModel.MaximumFileContentLength + 1);

        Assert.Equal(FrameworkDraftScreenViewModel.MaximumFileContentLength, draft.Content.Length);
        Assert.True(draft.HasContentError);
        Assert.Equal(draft.Content, draft.PreviewContent);
    }

    [Fact]
    public void ExpandedPreviewIsBoundedAndReported()
    {
        var draft = CreateDraft();
        AddPath(draft, "large-preview.txt");
        draft.VariableNameInput = "value";
        draft.VariableValueInput = new string('x', FrameworkDraftScreenViewModel.MaximumVariableValueLength);
        draft.AddVariableCommand.Execute(null);
        draft.Content = string.Concat(Enumerable.Repeat("{{value}}", 9));

        Assert.Contains("dépasse la limite", draft.PreviewError, StringComparison.Ordinal);
        Assert.Empty(draft.PreviewContent);
    }

    [Fact]
    public void ValidDraftConvertsToStrictDeclarativeRecipeWithoutPersistingVariableValues()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalFrameworkRecipeStore(Path.Combine(root, "recipes"));
            var draft = CreateDraft(store);
            SetValidIdentity(draft);
            draft.VariableNameInput = "workspaceName";
            draft.VariableValueInput = "private in-memory value";
            draft.AddVariableCommand.Execute(null);
            AddPath(draft, "config/custom.json");
            draft.Content = """{"Logging":{"Level":"{{workspaceName}}"}}""";
            AddPath(draft, "notes/Présentation.md");
            draft.SelectFileCommand.Execute("notes/Présentation.md");
            draft.Content = "# Texte libre\n{{workspaceName}}";
            AddPath(draft, "empty.txt");
            draft.SelectFileCommand.Execute("empty.txt");

            draft.SaveRecipeCommand.Execute(null);

            var recipePath = Path.Combine(root, "recipes", "mon-framework.json");
            Assert.True(File.Exists(recipePath), draft.RecipeStatus);
            using var stream = File.OpenRead(recipePath);
            var recipe = RecipeLoader.Load(stream);
            Assert.Equal("mon-framework", recipe.Id);
            Assert.Equal(recipe.Id, recipe.FrameworkId);
            Assert.Equal("Mon framework", recipe.Name);
            Assert.IsType<DotnetTemplateGenerator>(recipe.Generator);
            Assert.Contains(recipe.RequiredTools, item => item.Tool == RecipeTool.Dotnet);
            Assert.Contains(recipe.Variables, item => item.Id == "workspaceName");
            Assert.Empty(recipe.Modules);
            Assert.Empty(recipe.Templates);
            Assert.Collection(recipe.Steps,
                step => Assert.Equal(
                    new CreateFileRecipeStep("config/custom.json", """{"Logging":{"Level":"{{workspaceName}}"}}"""), step),
                step => Assert.Equal(new CreateFileRecipeStep("notes/Présentation.md", "# Texte libre\n{{workspaceName}}"), step),
                step => Assert.Equal(new CreateFileRecipeStep("empty.txt", string.Empty), step));
            Assert.Equal(new RecipeMetadata("Description du framework", "C#"), recipe.Metadata);

            var savedJson = File.ReadAllText(recipePath);
            Assert.DoesNotContain("private in-memory value", savedJson, StringComparison.Ordinal);
            Assert.DoesNotContain("run-executable", savedJson, StringComparison.Ordinal);
            Assert.Contains("enregistrée localement", draft.RecipeStatus, StringComparison.Ordinal);

            var exportPath = Path.Combine(root, "exported.json");
            draft.ExportToPath(exportPath);
            Assert.True(File.Exists(exportPath), draft.RecipeStatus);
            using var exportedStream = File.OpenRead(exportPath);
            var exported = RecipeLoader.Load(exportedStream);
            Assert.Equal(recipe.Id, exported.Id);
            Assert.Contains("exportée", draft.RecipeStatus, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void InvalidDraftsAndGeneratorCollisionsAreRejectedBeforeAnyWrite()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalFrameworkRecipeStore(Path.Combine(root, "recipes"));
            var invalid = CreateDraft(store);
            invalid.Description = "Description";
            invalid.Language = "C#";
            invalid.SaveRecipeCommand.Execute(null);
            Assert.Contains("Complétez", invalid.RecipeStatus, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "recipes")));

            var noBase = CreateDraft(store);
            SetValidIdentity(noBase);
            noBase.SelectedBaseGenerator = null;
            noBase.SaveRecipeCommand.Execute(null);
            Assert.Contains("explicitement", noBase.RecipeStatus, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "recipes")));

            var unresolvedVariable = CreateDraft(store);
            SetValidIdentity(unresolvedVariable);
            AddPath(unresolvedVariable, "custom.json");
            unresolvedVariable.Content = """{"Logging":{"Level":"{{missing}}"}}""";
            unresolvedVariable.SaveRecipeCommand.Execute(null);
            Assert.Contains("étape invalide", unresolvedVariable.RecipeStatus, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "recipes")));

            var collision = CreateDraft(store);
            SetValidIdentity(collision);
            AddPath(collision, "Program.cs");
            collision.Content = "// Ne pas remplacer le générateur.";
            collision.SaveRecipeCommand.Execute(null);
            Assert.Contains("tentent de créer", collision.RecipeStatus,
                StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "recipes")));

            var oversizedConfiguration = CreateDraft(store);
            SetValidIdentity(oversizedConfiguration);
            AddPath(oversizedConfiguration, "appsettings.json");
            oversizedConfiguration.Content = new string('x', FrameworkDraftScreenViewModel.MaximumFileContentLength + 1);
            oversizedConfiguration.SaveRecipeCommand.Execute(null);
            Assert.Contains("limité à", oversizedConfiguration.RecipeStatus, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "recipes")));

        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(FrameworkRecipeBase.Avalonia, "avalonia.app")]
    [InlineData(FrameworkRecipeBase.DotnetWebApi, "webapi")]
    public void ExplicitBaseSelectionDoesNotInferGeneratorFromLanguage(FrameworkRecipeBase selection, string template)
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalFrameworkRecipeStore(Path.Combine(root, "recipes"));
            var draft = CreateDraft(store);
            SetValidIdentity(draft);
            draft.Language = "Langage descriptif";
            draft.SelectedBaseGenerator = selection;
            draft.VariableNameInput = "_unused";
            draft.AddVariableCommand.Execute(null);
            AddPath(draft, "custom.txt");
            draft.Content = "texte";
            draft.SaveRecipeCommand.Execute(null);

            var recipe = store.FindById("mon-framework");
            Assert.NotNull(recipe);
            Assert.Equal(template, Assert.IsType<DotnetTemplateGenerator>(recipe.Generator).TemplateName);
            Assert.Equal("Langage descriptif", recipe.Metadata!.Language);
            Assert.Contains(recipe.Variables, variable => variable.Id == "_unused");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LocalSaveAndExportRefuseExistingFilesWithoutOverwriting()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var store = new LocalFrameworkRecipeStore(Path.Combine(root, "recipes"));
            var draft = CreateDraft(store);
            SetValidIdentity(draft);
            draft.SaveRecipeCommand.Execute(null);
            var savedPath = Path.Combine(root, "recipes", "mon-framework.json");
            var savedContents = File.ReadAllBytes(savedPath);

            draft.SaveRecipeCommand.Execute(null);

            Assert.Contains("déjà utilisé", draft.RecipeStatus, StringComparison.Ordinal);
            Assert.Equal(savedContents, File.ReadAllBytes(savedPath));

            var exportPath = Path.Combine(root, "existing.json");
            var originalExport = Encoding.UTF8.GetBytes("keep this file");
            File.WriteAllBytes(exportPath, originalExport);
            draft.ExportToPath(exportPath);

            Assert.Contains("Impossible d’exporter", draft.RecipeStatus, StringComparison.Ordinal);
            Assert.Equal(originalExport, File.ReadAllBytes(exportPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SaveAndExportFailuresLeaveTheDraftInMemory()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var blockedDirectory = Path.Combine(root, "not-a-directory");
            File.WriteAllText(blockedDirectory, "preserve");
            var saveDraft = CreateDraft(new LocalFrameworkRecipeStore(blockedDirectory));
            SetValidIdentity(saveDraft);
            saveDraft.SaveRecipeCommand.Execute(null);
            Assert.Contains("Impossible d’enregistrer", saveDraft.RecipeStatus, StringComparison.Ordinal);
            Assert.Equal("preserve", File.ReadAllText(blockedDirectory));

            var exportDraft = CreateDraft(new LocalFrameworkRecipeStore(Path.Combine(root, "recipes")));
            SetValidIdentity(exportDraft);
            exportDraft.ExportToPath(Path.Combine(root, "missing", "recipe.json"));
            Assert.Contains("Impossible d’exporter", exportDraft.RecipeStatus, StringComparison.Ordinal);
            Assert.Contains("n’existe pas", exportDraft.RecipeStatus, StringComparison.Ordinal);

            exportDraft.ExportToPath(Path.Combine(root, "recipe.txt"));
            Assert.Contains("extension .json", exportDraft.RecipeStatus, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(root, "recipes")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static FrameworkDraftScreenViewModel CreateDraft(LocalFrameworkRecipeStore? recipeStore = null)
    {
        var shell = new MainWindowViewModel(
            FrameworkCatalog.LoadEmbedded(),
            null,
            new NoGeneration(),
            frameworkRecipeStore: recipeStore);
        return shell.FrameworkDraftScreen;
    }

    private static void SetValidIdentity(FrameworkDraftScreenViewModel draft)
    {
        draft.Name = "Mon framework";
        draft.Description = "Description du framework";
        draft.Language = "C#";
        draft.SelectedBaseGenerator = FrameworkRecipeBase.DotnetWebApi;
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-framework-draft-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void AddPath(FrameworkDraftScreenViewModel draft, string path)
    {
        draft.FilePathInput = path;
        draft.AddFileCommand.Execute(null);
        Assert.Empty(draft.FilePathError);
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
