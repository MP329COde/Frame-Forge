using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Core;
using FrameForge.Desktop.Controls;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class HelpHintTests
{
    [Fact]
    public async Task HintIsAKeyboardFocusableButtonWithAnAccessibleName()
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var hint = new HelpHint { Topic = "plan" };
            var window = new Window { Width = 500, Height = 300, Content = new StackPanel { Children = { hint } } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                Assert.True(hint.Focusable);
                Assert.True(hint.IsTabStop);
                Assert.True(hint.IsEnabled);
                Assert.Equal("Aide : Plan de génération", AutomationProperties.GetName(hint));
                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(hint)));
                Assert.NotNull(hint.Flyout);
                Assert.True(hint.Width >= 24 && hint.Height >= 24);
                Assert.Equal(new Avalonia.Thickness(1), hint.BorderThickness);
                hint.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                Assert.True(hint.IsFocused);
                Assert.Equal(new Avalonia.Thickness(2), hint.BorderThickness);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task LearnMoreOpensTheMatchingDocumentationSection()
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var shell = new MainWindowViewModel(FrameworkCatalog.LoadEmbedded(), null, new NoGeneration());
            var hint = new HelpHint { Topic = "network-consent" };
            Assert.True(hint.OpenDocumentation(shell));
            Assert.True(shell.IsDocumentationPage);
            Assert.Equal("GLOSSAIRE.md", shell.DocumentationScreen.SelectedDocument?.Path);
            Assert.Equal("Consentement réseau", shell.DocumentationScreen.SelectedSection?.Title);
            Assert.False(new HelpHint { Topic = "inconnu" }.OpenDocumentation(shell));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MarkdownTextRendersStructureAndRaisesInternalLinks()
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var view = new MarkdownText
            {
                Markdown = "# Titre\n\nTexte avec **gras**, `code` et [aide](GLOSSAIRE.md#recette) et [site](https://exemple.invalid).\n\n- un\n- deux\n\n| A | B |\n| --- | --- |\n| 1 | 2 |\n\n```sh\nframeforge --help\n```\n",
            };
            string? activated = null;
            view.LinkActivated += (_, target) => activated = target;
            var window = new Window { Width = 600, Height = 600, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var texts = view.GetVisualDescendants().OfType<TextBlock>()
                    .Select(text => text.Inlines is { Count: > 0 } inlines
                        ? string.Concat(inlines.OfType<Avalonia.Controls.Documents.Run>().Select(run => run.Text))
                        : text.Text)
                    .ToList();
                Assert.Contains("Titre", texts);
                Assert.Contains("un", texts);
                Assert.Contains("B", texts);
                Assert.Contains(texts, text => text is not null && text.Contains("gras", StringComparison.Ordinal)
                                               && text.Contains("site (https://exemple.invalid)", StringComparison.Ordinal));
                Assert.Contains(view.GetVisualDescendants().OfType<SelectableTextBlock>(),
                    text => text.Text == "frameforge --help");
                var links = view.GetVisualDescendants().OfType<Button>().ToList();
                var link = Assert.Single(links);
                Assert.Equal("Ouvrir la section : aide", AutomationProperties.GetName(link));
                link.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.Equal("GLOSSAIRE.md#recette", activated);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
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
