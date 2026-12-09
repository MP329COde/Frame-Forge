using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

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

    private static FrameworkDraftScreenViewModel CreateDraft()
    {
        var shell = new MainWindowViewModel(
            FrameworkCatalog.LoadEmbedded(),
            null,
            new NoGeneration());
        return shell.FrameworkDraftScreen;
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
