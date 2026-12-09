using System.Collections.Concurrent;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
        "Personnel", "Documentation", "Terminal", "Activité", "Paramètres", "Services"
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
            $"frameforge-ui-{theme.ToLowerInvariant()}-{width}x{height}-{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}");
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
                        var sidebar = Assert.Single(window.GetVisualDescendants().OfType<Border>(),
                            border => border.Classes.Contains("sidebar"));
                        foreach (var button in sidebar.GetVisualDescendants().OfType<Button>()
                            .Where(button => button.IsVisible && button.Classes.Contains("nav")))
                        {
                            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)));
                            var icon = Assert.Single(button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>());
                            var position = Assert.IsType<Point>(icon.TranslatePoint(default, sidebar));
                            Assert.True(position.X >= 0 && position.X + icon.Bounds.Width <= sidebar.Bounds.Width,
                                $"Icône hors de la navigation : {AutomationProperties.GetName(button)}");
                        }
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
                            "Services" => "ServicesView",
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
                        if (screen is not ("Dépendances" or "Paramètres"))
                        {
                            foreach (var input in view.GetVisualDescendants().OfType<TextBox>()
                                .Where(input => input.IsEffectivelyVisible))
                            {
                                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(input)),
                                    $"Champ sans nom accessible dans {screen}.");
                            }
                        }
                        if (screen == "Comparer")
                        {
                            var comparisonGrid = Assert.Single(view.GetVisualDescendants().OfType<UniformGrid>());
                            Assert.Equal(shell.CompareScreen.CompareCount, comparisonGrid.Columns);
                        }
                        var screenHost = Assert.IsType<StackPanel>(view.Parent);
                        Assert.Same(view, Assert.Single(screenHost.Children.OfType<UserControl>(),
                            candidate => candidate.IsVisible));
                        if (screen is "Catalogue" or "Personnel")
                        {
                            Assert.Contains(view.GetVisualDescendants().OfType<TextBox>(),
                                input => AutomationProperties.GetName(input) == "Rechercher dans le catalogue");
                            Assert.Contains(view.GetVisualDescendants().OfType<Button>(),
                                button => AutomationProperties.GetName(button)?.Contains("des favoris", StringComparison.Ordinal) == true);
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
                        if (screen == "Assistant")
                        {
                            Assert.Contains(view.GetVisualDescendants().OfType<TextBox>(),
                                input => AutomationProperties.GetName(input) == "Nom du projet");
                            Assert.Contains(view.GetVisualDescendants().OfType<TextBox>(),
                                input => AutomationProperties.GetName(input) == "Rechercher un framework générable");
                        }
                        if (screen == "Services")
                        {
                            Assert.True(shell.IsServicesPage);
                            Assert.True(shell.ServicesScreen.IsActive);
                            Assert.Equal("GÉRER", shell.CurrentPageSection);
                            Assert.Equal(3, shell.ServicesScreen.Services.Count);
                            Assert.All(shell.ServicesScreen.Services,
                                service => Assert.Contains("test isolé", service.State, StringComparison.Ordinal));
                            Assert.Contains(view.GetVisualDescendants().OfType<Button>(),
                                button => Equals(button.Content, "Actualiser") && button.IsEffectivelyVisible);
                        }

                        using var frame = window.CaptureRenderedFrame();
                        Assert.NotNull(frame);
                        Assert.Equal(new PixelSize(width, height), frame.PixelSize);
                        using var encoded = new MemoryStream();
                        frame.Save(encoded, new PngBitmapEncoderOptions());
                        if (screen == "Accueil")
                        {
                            var logo = Assert.Single(window.GetVisualDescendants().OfType<Avalonia.Svg.Svg>());
                            Assert.True(logo.IsEffectivelyVisible && logo.Bounds.Width > 0 && logo.Bounds.Height > 0);
                            Assert.Equal(theme == "Clair" ? "/Assets/FrameForgeLogoLight.svg" : "/Assets/FrameForgeLogoDark.svg",
                                logo.Path);
                            var origin = Assert.IsType<Point>(logo.TranslatePoint(default, window));
                            using var bitmap = SkiaSharp.SKBitmap.Decode(encoded.ToArray());
                            Assert.NotNull(bitmap);
                            var orangePixels = 0;
                            for (var y = Math.Max(0, (int)origin.Y); y < Math.Min(height, (int)Math.Ceiling(origin.Y + logo.Bounds.Height)); y++)
                            {
                                for (var x = Math.Max(0, (int)origin.X); x < Math.Min(width, (int)Math.Ceiling(origin.X + logo.Bounds.Width)); x++)
                                {
                                    var pixel = bitmap.GetPixel(x, y);
                                    if (pixel.Red > 180 && pixel.Green is > 35 and < 160 && pixel.Blue < 105)
                                    {
                                        orangePixels++;
                                    }
                                }
                            }

                            Assert.True(orangePixels >= 10, "Le logo SVG doit être réellement dessiné dans l’en-tête.");
                        }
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
    public async Task KeyboardFocusHasVisibleContrastAndPaletteRestoresIt()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-focus-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(() =>
            {
                var window = UiTestApplication.CreateWindow(directory, "Clair");
                try
                {
                    window.Show();
                    Render(window);
                    var sidebarToggle = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
                        button => AutomationProperties.GetName(button) == "Afficher ou réduire la navigation");
                    Assert.True(sidebarToggle.Focus(NavigationMethod.Tab));
                    Render(window);
                    Assert.Same(sidebarToggle, window.FocusManager!.GetFocusedElement());
                    Assert.Equal(new Thickness(2), sidebarToggle.BorderThickness);
                    Assert.True(Application.Current!.TryGetResource("FocusRingBrush", ThemeVariant.Light, out var focusBrush));
                    Assert.Equal(Assert.IsType<SolidColorBrush>(focusBrush).Color,
                        Assert.IsType<SolidColorBrush>(sidebarToggle.BorderBrush).Color);
                    var modifier = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
                    Press(window, Key.K, modifier, PhysicalKey.K);
                    Dispatcher.UIThread.RunJobs();
                    Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
                    Dispatcher.UIThread.RunJobs();
                    Assert.Same(sidebarToggle, window.FocusManager!.GetFocusedElement());
                    Press(window, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab);
                    Assert.NotSame(sidebarToggle, window.FocusManager.GetFocusedElement());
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

    [Theory]
    [InlineData(900, 600)]
    [InlineData(1440, 900)]
    public async Task PopulatedViewsKeepActionsInsideContent(int width, int height)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-layout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(async () =>
            {
                var window = UiTestApplication.CreateWindow(directory);
                try
                {
                    window.Width = width;
                    window.Height = height;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    shell.TemplatesScreen.TemplateName = "Modèle de test avec un nom long";
                    shell.TemplatesScreen.SaveCurrentSelectionCommand.Execute(null);
                    Assert.Single(shell.TemplatesScreen.Presets);
                    shell.FrameworkDraftScreen.FilePathInput = $"src/{new string('a', 100)}.cs";
                    shell.FrameworkDraftScreen.AddFileCommand.Execute(null);
                    Assert.Single(shell.FrameworkDraftScreen.Files);
                    shell.DescriptionScreen.ProjectDescription = "Créer une interface React pour le web";
                    await shell.DescriptionScreen.AnalyzeDescriptionCommand.ExecuteAsync(null);
                    Assert.True(shell.DescriptionScreen.HasDescriptionRecommendations);
                    foreach (var (page, viewName) in new[]
                    {
                        ("Modèles", "TemplatesView"), ("Brouillon", "FrameworkDraftView"), ("Décrire", "DescriptionView")
                    })
                    {
                        UiTestApplication.Navigate(shell, page);
                        Render(window);
                        var view = Assert.Single(window.GetVisualDescendants().OfType<UserControl>(),
                            item => item.GetType().Name == viewName);
                        var panels = view.GetVisualDescendants().OfType<WrapPanel>()
                            .Where(panel => panel.Children.OfType<Button>().Count() >= 4).ToArray();
                        Assert.NotEmpty(panels);
                        foreach (var button in panels.SelectMany(panel => panel.Children.OfType<Button>()))
                        {
                            var origin = Assert.IsType<Point>(button.TranslatePoint(default, view));
                            Assert.True(origin.X >= 0 && origin.X + button.Bounds.Width <= view.Bounds.Width + 1,
                                $"{page}: bouton hors du contenu");
                        }
                    }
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
