using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class DocumentationScreenViewModelTests
{
    [Fact]
    public void EmbeddedDocumentsRemainAvailableWithoutRepositoryOrNetwork()
    {
        var documents = OfflineDocumentation.LoadEmbedded();
        var cli = Assert.Single(documents, document => document.Path == "CLI.md");
        Assert.Contains("frameforge", cli.Content, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(cli.Sections);
        Assert.Contains(documents, document => document.Path.StartsWith("adr/", StringComparison.Ordinal));
    }

    [Fact]
    public void HeadingsInsideFencedCodeDoNotPolluteTableOfContents()
    {
        var document = OfflineDocumentation.Parse("example.md", """
            # Guide
            Texte d’introduction.
            ```sh
            # Commentaire de script
            ```
            ## Utilisation
            ~~~~text
            ## Pas un titre
            ~~~
            # Toujours du code
            ~~~~
            ## Configuration
            Texte final.
            """);

        Assert.Equal(["Guide", "Utilisation", "Configuration"], document.Sections.Select(section => section.Title));
        Assert.Contains("# Commentaire de script", document.Sections[0].Content, StringComparison.Ordinal);
        Assert.Contains("Texte final.", document.Sections[2].Content, StringComparison.Ordinal);
    }

    [Fact]
    public void DocumentationNavigationSearchAndTableOfContentsShowRealSections()
    {
        var shell = new MainWindowViewModel(FrameworkCatalog.LoadEmbedded(), null, new NoGeneration());
        var screen = shell.DocumentationScreen;

        shell.NavigateToDocumentationCommand.Execute(null);
        Assert.True(screen.IsActive);
        Assert.Equal("SYSTÈME", shell.CurrentPageSection);
        var document = screen.Documents.Single(item => item.Path == "CLI.md");
        screen.SelectedDocument = document;
        var section = document.Sections.First(item => item.Title.Contains("Codes", StringComparison.OrdinalIgnoreCase));
        screen.SearchQuery = "codes";
        var result = screen.SearchResults.First(item => item.Document == document && item.Section == section);
        screen.OpenSearchResultCommand.Execute(result);
        Assert.Same(section, screen.SelectedSection);
        Assert.Equal(section.Content, screen.DisplayContent);
        screen.ShowWholeDocumentCommand.Execute(null);
        Assert.Equal(document.Content, screen.DisplayContent);

        screen.SearchQuery = "recherche introuvable a73f1";
        Assert.True(screen.HasNoResults);
        screen.SearchQuery = "  ";
        Assert.False(screen.IsSearching);
        Assert.Empty(screen.SearchResults);
        shell.NavigateBackCommand.Execute(null);
        Assert.False(screen.IsActive);
    }

    [Fact]
    public void SearchIgnoresFrenchAccentsAndCase()
    {
        Assert.True(OfflineDocumentation.Contains("Dépendances et sécurité", "DEPENDANCES"));
        Assert.True(OfflineDocumentation.Contains("Dépendances et sécurité", "securite"));
        Assert.False(OfflineDocumentation.Contains("Dépendances", "outils"));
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
