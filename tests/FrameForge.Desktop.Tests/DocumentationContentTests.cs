using System.Text.RegularExpressions;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed partial class DocumentationContentTests
{
    private static readonly string[] GuideFiles =
    [
        "DEMARRAGE.md", "GLOSSAIRE.md", "ECRANS.md", "CLI.md", "FAQ.md", "DEPANNAGE.md", "CONFIDENTIALITE.md", "PREPARER-MON-POSTE.md",
    ];

    [Fact]
    public void ProductGuidesAreEmbeddedAndListedFirst()
    {
        var shell = new MainWindowViewModel(FrameworkCatalog.LoadEmbedded(), null, new NoGeneration());
        var documents = shell.DocumentationScreen.Documents;
        Assert.Equal(GuideFiles, documents.Take(GuideFiles.Length).Select(document => document.Path));
        Assert.Equal("DEMARRAGE.md", shell.DocumentationScreen.SelectedDocument?.Path);
        foreach (var path in GuideFiles)
        {
            var document = Assert.Single(documents, candidate => candidate.Path == path);
            Assert.True(document.Content.Length > 500, $"{path} est trop court pour servir de guide.");
            Assert.True(document.Sections.Count >= 2, $"{path} doit avoir un sommaire.");
        }
    }

    [Fact]
    public void EveryHelpTopicPointsToAnExistingSection()
    {
        var documents = OfflineDocumentation.LoadEmbedded();
        Assert.True(HelpTopics.Topics.Count >= 8);
        Assert.Equal(HelpTopics.Topics.Count, HelpTopics.Topics.Select(topic => topic.Key).Distinct().Count());
        foreach (var topic in HelpTopics.Topics)
        {
            Assert.False(string.IsNullOrWhiteSpace(topic.Summary));
            var document = Assert.Single(documents, candidate => candidate.Path == topic.DocumentPath);
            Assert.Contains(document.Sections, section => section.Title == topic.SectionTitle);
        }
    }

    [Fact]
    public void InternalMarkdownLinksOfEveryEmbeddedDocumentResolve()
    {
        var documents = OfflineDocumentation.LoadEmbedded();
        var broken = new List<string>();
        foreach (var document in documents)
        {
            foreach (var section in document.Sections)
            {
                foreach (Match link in LinkPattern().Matches(section.Content))
                {
                    var target = link.Groups[1].Value;
                    var isInternalDocument = !target.Contains("://", StringComparison.Ordinal)
                        && (target.StartsWith('#') || target.Contains(".md", StringComparison.Ordinal))
                        && !target.StartsWith("../", StringComparison.Ordinal)
                        || document.Path.Contains('/', StringComparison.Ordinal) && target.StartsWith("../", StringComparison.Ordinal)
                           && target.Contains(".md", StringComparison.Ordinal) && !target.Contains("../../", StringComparison.Ordinal);
                    if (isInternalDocument && OfflineDocumentation.ResolveLink(documents, document, target) is null)
                    {
                        broken.Add($"{document.Path} -> {target}");
                    }
                }
            }
        }

        Assert.Empty(broken);
    }

    [Fact]
    public void OpenTopicAndLinksNavigateWithinTheEmbeddedDocumentation()
    {
        var shell = new MainWindowViewModel(FrameworkCatalog.LoadEmbedded(), null, new NoGeneration());
        var screen = shell.DocumentationScreen;
        Assert.True(screen.OpenTopic("GLOSSAIRE.md", "Consentement réseau"));
        Assert.Equal("GLOSSAIRE.md", screen.SelectedDocument?.Path);
        Assert.Equal("Consentement réseau", screen.SelectedSection?.Title);
        Assert.False(screen.OpenTopic("INCONNU.md"));
        Assert.False(screen.OpenTopic("GLOSSAIRE.md", "Section inexistante"));

        screen.OpenTopic("DEMARRAGE.md");
        screen.OpenLinkCommand.Execute("GLOSSAIRE.md#plan-de-génération");
        Assert.Equal("Plan de génération", screen.SelectedSection?.Title);
        screen.OpenLinkCommand.Execute("https://exemple.invalid/");
        Assert.Equal("Plan de génération", screen.SelectedSection?.Title);
    }

    [Theory]
    [InlineData("Plan de génération", "plan-de-génération")]
    [InlineData("Modèle (préréglage)", "modèle-préréglage")]
    [InlineData("Docker est arrêté ou inaccessible", "docker-est-arrêté-ou-inaccessible")]
    public void SlugFollowsTheHeadingAnchorConvention(string heading, string expected) =>
        Assert.Equal(expected, OfflineDocumentation.Slug(heading));

    [GeneratedRegex(@"\]\(([^)\s]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();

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
