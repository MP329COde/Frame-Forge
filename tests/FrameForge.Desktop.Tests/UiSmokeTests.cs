using System.Collections.Concurrent;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Core;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;
using Xunit.Abstractions;

namespace FrameForge.Desktop.Tests;

[CollectionDefinition("Avalonia UI", DisableParallelization = true)]
public sealed class UiTestCollection;

[Collection("Avalonia UI")]
public sealed class UiSmokeTests(ITestOutputHelper output)
{
    private static readonly string[] Screens =
    [
        "Accueil", "Projets", "Dépendances", "Outils", "Diagnostic", "Décrire",
        "Modèles", "Brouillon", "Comparer", "Assistant", "Fiche", "Catalogue",
        "Personnel", "Documentation", "Terminal", "Activité", "Paramètres"
    ];

    [Fact]
    public async Task BundledFontsResolveToTheirRealGlyphTypefaces()
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);

        await session.Dispatch(() =>
        {
            AssertFontLoaded("SansFontFamily", "Inter");
            AssertFontLoaded("CodeFontFamily", "JetBrains Mono");
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(900, 600, "Sombre")]
    [InlineData(900, 600, "Clair")]
    [InlineData(1440, 900, "Sombre")]
    [InlineData(1440, 900, "Clair")]
    public async Task MainWindow_RendersAllDeliveredScreens(int width, int height, string theme)
    {
        var captureRoot = Environment.GetEnvironmentVariable("FRAMEFORGE_UI_CAPTURE_DIRECTORY");
        var captureDirectory = Path.Combine(
            string.IsNullOrWhiteSpace(captureRoot)
                ? Path.Combine(AppContext.BaseDirectory, "ui-captures")
                : Path.GetFullPath(captureRoot),
            $"frameforge-ui-{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(captureDirectory);
        output.WriteLine($"Captures PNG : {captureDirectory}");
        var storageDirectory = Path.Combine(captureDirectory, "isolated-data");
        var recipes = new LocalFrameworkRecipeStore(Path.Combine(storageDirectory, "recipes"));
        recipes.Save(FrameworkRecipeBuilder.Build(
            "Recette de test interface", "Recette déclarative isolée du test d’interface.", "C#",
            FrameworkRecipeBase.DotnetWebApi, [new FrameworkDraftFile("notice.txt", "{{projectName}}")], []));

        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        var bindingLog = new BindingLogSink();
        var (captures, errors) = await session.Dispatch(async () =>
        {
            var renderedCaptures = new List<(string Screen, byte[] Png)>();
            var renderingErrors = new List<string>();
            foreach (var screen in Screens)
            {
                try
                {
                    Assert.Null(Application.Current?.ApplicationLifetime);
                    var previousSink = Logger.Sink;
                    Logger.Sink = bindingLog;
                    var window = UiTestApplication.CreateWindow(storageDirectory, theme);
                    try
                    {
                        var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                        await shell.ProjectsScreen.LoadProjectHistoryAsync();
                        UiTestApplication.Navigate(shell, screen);
                        Assert.Equal(screen switch
                        {
                            "Décrire" => "Décrire un projet",
                            "Brouillon" => "Nouveau framework",
                            "Assistant" => "Nouveau projet",
                            "Fiche" => "Détail",
                            "Personnel" => "Catalogue",
                            _ => screen
                        }, shell.CurrentPage);
                        window.Width = width;
                        window.Height = height;
                        window.Show();
                        await shell.HomeScreen.RefreshToolReadinessCommand.ExecutionTask!;
                        if (screen == "Activité")
                        {
                            await shell.ActivityScreen.RefreshActivityCommand.ExecuteAsync(null);
                        }

                        Render(window);
                        Assert.Equal(new Size(width, height), window.Bounds.Size);
                        Assert.Equal(width >= 1100, shell.IsSidebarExpanded);
                        Assert.Equal(theme == "Clair" ? ThemeVariant.Light : ThemeVariant.Dark,
                            window.ActualThemeVariant);
                        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                            text => text.IsEffectivelyVisible && text.Classes.Contains("page-title")
                                && text.Text == shell.CurrentPage);
                        var viewName = screen switch
                        {
                            "Accueil" => "HomeView",
                            "Projets" => "ProjectsView",
                            "Dépendances" => "DependenciesView",
                            "Outils" => "ToolsView",
                            "Diagnostic" => "DiagnosticsView",
                            "Décrire" => "DescriptionView",
                            "Modèles" => "TemplatesView",
                            "Brouillon" => "FrameworkDraftView",
                            "Comparer" => "CompareView",
                            "Assistant" => "NewProjectView",
                            "Fiche" => "FrameworkDetailView",
                            "Personnel" => "CatalogView",
                            "Catalogue" => "CatalogView",
                            "Documentation" => "DocumentationView",
                            "Terminal" => "TerminalView",
                            "Activité" => "ActivityView",
                            "Paramètres" => "SettingsView",
                            _ => throw new InvalidOperationException(screen)
                        };
                        var view = Assert.Single(window.GetVisualDescendants().OfType<UserControl>(),
                            candidate => candidate.GetType().Name == viewName);
                        var content = Assert.IsAssignableFrom<Control>(view.Content);
                        Assert.True(content.IsEffectivelyVisible, $"{screen} doit être visible.");
                        Assert.True(content.Bounds.Width > 0 && content.Bounds.Height > 0);
                        var screenHost = Assert.IsType<StackPanel>(view.Parent);
                        Assert.Same(view, Assert.Single(screenHost.Children.OfType<UserControl>(),
                            candidate => candidate.IsVisible));
                        if (screen is "Catalogue" or "Personnel")
                        {
                            foreach (var filter in view.GetVisualDescendants().OfType<Button>()
                                .Where(button => button.DataContext is CatalogFilterOptionViewModel))
                            {
                                var origin = Assert.IsType<Point>(filter.TranslatePoint(default, view));
                                Assert.True(origin.X >= 0 && origin.X + filter.Bounds.Width <= view.Bounds.Width + 1,
                                    "Les filtres doivent revenir à la ligne sans déborder du catalogue.");
                            }
                        }
                        if (screen == "Personnel")
                        {
                            Assert.Equal("Personnel", shell.CatalogScreen.SelectedCategory);
                            Assert.Single(shell.CatalogScreen.FilteredFrameworks);
                        }

                        using var frame = window.CaptureRenderedFrame();
                        Assert.NotNull(frame);
                        Assert.Equal(new PixelSize(width, height), frame.PixelSize);
                        using var encoded = new MemoryStream();
                        frame.Save(encoded, new PngBitmapEncoderOptions());
                        renderedCaptures.Add((screen, encoded.ToArray()));
                    }
                    finally
                    {
                        window.Close();
                        Logger.Sink = previousSink;
                    }
                }
                catch (Exception exception)
                {
                    renderingErrors.Add($"{screen}: {exception}");
                }
            }

            return (renderedCaptures, renderingErrors);
        }, CancellationToken.None);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (screen, png) in captures)
        {
            var path = Path.Combine(captureDirectory, $"{Array.IndexOf(Screens, screen):00}-{screen}.png");
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            file.Write(png);
            Assert.True(png.Length > 100);
            Assert.True(hashes.Add(Convert.ToHexString(SHA256.HashData(png))),
                $"La capture de {screen} ne doit pas répéter une autre vue.");
        }

        foreach (var message in bindingLog.Messages.Distinct(StringComparer.Ordinal))
        {
            output.WriteLine(message);
        }

        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
        Assert.True(bindingLog.CriticalMessages.IsEmpty,
            string.Join(Environment.NewLine, bindingLog.CriticalMessages.Distinct(StringComparer.Ordinal)));
        Assert.Equal(Screens.Length, hashes.Count);
    }

    [Fact]
    public async Task KeyboardShortcutsUseTheRealWindowInputRoute()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-input-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(() =>
            {
                var window = UiTestApplication.CreateWindow(directory);
                try
                {
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    var modifier = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
                    Press(window, Key.K, modifier, PhysicalKey.K);
                    Assert.True(shell.IsPaletteOpen);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Equal("Rechercher dans la palette de commandes",
                        AutomationProperties.GetName(Assert.IsAssignableFrom<Control>(
                            window.FocusManager!.GetFocusedElement())));
                    Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
                    Assert.False(shell.IsPaletteOpen);
                    Press(window, Key.J, modifier, PhysicalKey.J);
                    Assert.True(shell.IsTerminalPage);
                    Press(window, Key.OemComma, modifier, PhysicalKey.Comma);
                    Assert.True(shell.IsSettingsPage);
                    Press(window, Key.P, modifier, PhysicalKey.P);
                    Assert.True(shell.IsCatalogPage);
                    Press(window, Key.N, modifier, PhysicalKey.N);
                    Assert.True(shell.IsNewProjectPage);
                    var expanded = shell.IsSidebarExpanded;
                    Press(window, Key.B, modifier, PhysicalKey.B);
                    Assert.Equal(!expanded, shell.IsSidebarExpanded);
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers, PhysicalKey physicalKey)
    {
        window.KeyPress(key, modifiers, physicalKey, null);
        window.KeyRelease(key, modifiers, physicalKey, null);
    }

    private static void Render(Window window)
    {
        window.InvalidateVisual();
        window.InvalidateMeasure();
        window.Measure(window.Bounds.Size);
        window.Arrange(new Rect(window.Bounds.Size));
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
    }

    private static void AssertFontLoaded(string resourceName, string expectedFamilyName)
    {
        var application = Application.Current!;
        Assert.True(application.TryGetResource(resourceName, application.ActualThemeVariant, out var resource));
        var family = Assert.IsType<FontFamily>(resource);
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out var glyphTypeface));
        Assert.Equal(expectedFamilyName, glyphTypeface.FamilyName);
    }

    private sealed class BindingLogSink : ILogSink
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ConcurrentQueue<string> CriticalMessages { get; } = new();

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Error || (area == LogArea.Binding && level >= LogEventLevel.Warning);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source,
            string messageTemplate, params object?[] propertyValues)
        {
            var message = $"{level} [{area}] {source?.GetType().Name}: {messageTemplate} | "
                + string.Join(" | ", propertyValues.Select(value => value?.ToString()));
            Messages.Enqueue(message);
            // Hidden detail panels bind before a project, dependency or framework has been selected.
            var isEmptySelection = area == LogArea.Binding && level == LogEventLevel.Warning
                && propertyValues.Length == 4 && propertyValues[3]?.ToString() == "Value is null."
                && propertyValues[2]?.ToString() is "SelectedProject" or "SelectedDependency" or "SelectedFramework";
            if (!isEmptySelection)
            {
                CriticalMessages.Enqueue(message);
            }
        }
    }
}
