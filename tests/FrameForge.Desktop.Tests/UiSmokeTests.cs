using System.Collections.Concurrent;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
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
            AssertFontLoaded("SansFontFamily", "IBM Plex Sans");
            AssertFontLoaded("CodeFontFamily", "JetBrains Mono");
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(500)]
    [InlineData(600)]
    public async Task PlexSansResolvesEmbeddedWeightsWithFrenchGlyphs(int weight)
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);

        await session.Dispatch(() =>
        {
            var application = Application.Current!;
            Assert.True(application.TryGetResource("SansFontFamily", application.ActualThemeVariant, out var resource));
            var typeface = new Typeface(Assert.IsType<FontFamily>(resource), FontStyle.Normal, (FontWeight)weight);
            Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface));
            Assert.Contains("IBM Plex Sans", glyphTypeface.FamilyName, StringComparison.Ordinal);
            foreach (var character in "œŒéèçà«»’")
            {
                Assert.True(glyphTypeface.CharacterToGlyphMap.ContainsGlyph(character), $"Glyphe absent : {character}");
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ConfirmationDialogFocusesCancelAndExposesAccessibleNames()
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var dialog = new FrameForge.Desktop.Views.ConfirmationDialog(
                new ConfirmationRequest("Supprimer le modèle", "Cette action est définitive.", "Supprimer"));
            dialog.Show();
            Dispatcher.UIThread.RunJobs();

            var buttons = dialog.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(2, buttons.Length);
            Assert.All(buttons, button =>
                Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(button))));
            Assert.Equal("Supprimer le modèle", AutomationProperties.GetName(dialog));
            var cancel = buttons.Single(button => AutomationProperties.GetName(button) == "Annuler");
            Assert.True(cancel.IsCancel);
            Assert.True(cancel.IsFocused, "Le focus initial doit être sur Annuler pour une action destructive.");
            Assert.True(buttons.Single(button => button != cancel).IsDefault);
            dialog.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AccessibilityPreferencesAreAppliedToTheRenderedWindow()
    {
        var storageDirectory = Path.Combine(
            Path.GetTempPath(), $"frameforge-a11y-{Guid.NewGuid():N}");
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(() =>
            {
                var window = UiTestApplication.CreateWindow(storageDirectory, "Sombre", reduceMotion: false);
                var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                window.Width = 1440;
                window.Height = 900;
                window.Show();
                var host = window.FindControl<Avalonia.Controls.LayoutTransformControl>("ScaleHost");
                Assert.NotNull(host);
                Assert.Null(host.LayoutTransform);
                Assert.DoesNotContain("reduce-motion", window.Classes);

                shell.TextScale = "150 %";
                shell.ReduceMotion = true;

                var scale = Assert.IsType<Avalonia.Media.ScaleTransform>(host.LayoutTransform);
                Assert.Equal(1.5, scale.ScaleX);
                Assert.Contains("reduce-motion", window.Classes);
                var button = window.GetVisualDescendants().OfType<Avalonia.Controls.Button>().First();
                Assert.Null(button.Transitions);
                window.Close();
            }, CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(storageDirectory))
            {
                TestCleanup.DeleteDirectory(storageDirectory);
            }
        }
    }

    [Theory]
    [InlineData(900, 600, "Sombre")]
    [InlineData(900, 600, "Clair")]
    [InlineData(1099, 700, "Sombre")]
    [InlineData(1100, 700, "Clair")]
    [InlineData(1280, 800, "Sombre")]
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
                                && text.Text == shell.CurrentPageTitle);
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
                        foreach (var input in view.GetVisualDescendants().OfType<TextBox>()
                            .Where(input => input.IsEffectivelyVisible && input.TemplatedParent is null))
                        {
                            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(input)),
                                $"Champ sans nom accessible dans {screen}.");
                        }
                        foreach (var selector in view.GetVisualDescendants().OfType<SelectingItemsControl>()
                            .Where(input => input is ComboBox or ListBox
                                && input.IsEffectivelyVisible && input.TemplatedParent is null))
                        {
                            Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(selector)),
                                $"Sélecteur {selector.GetType().Name} sans nom accessible dans {screen}.");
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
                            var marks = view.GetVisualDescendants().OfType<TextBlock>()
                                .Where(text => text.DataContext is FrameworkCardViewModel card
                                    && text.Text == card.VisualMark && text.Parent is Border).ToArray();
                            Assert.NotEmpty(marks);
                            Assert.True(Application.Current!.TryGetResource("OnFrameworkBrush", window.ActualThemeVariant, out var markBrush));
                            Assert.All(marks, mark => Assert.Equal(Assert.IsType<SolidColorBrush>(markBrush).Color,
                                Assert.IsType<SolidColorBrush>(mark.Foreground).Color));
                            Assert.Contains(view.GetVisualDescendants().OfType<ListBox>(),
                                list => AutomationProperties.GetName(list) == "Liste des frameworks");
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
                            Assert.Equal("Mon poste", shell.CurrentPageSection);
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
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData(900, 600)]
    [InlineData(1440, 900)]
    public async Task DeliveredScreensExposeNamesAndAcceptKeyboardFocus(int width, int height)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-accessibility-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(async () =>
            {
                var window = UiTestApplication.CreateWindow(directory);
                var failures = new List<string>();
                try
                {
                    window.Width = width;
                    window.Height = height;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    await shell.ProjectsScreen.LoadProjectHistoryAsync();
                    foreach (var screen in Screens)
                    {
                        UiTestApplication.Navigate(shell, screen);
                        Render(window);
                        var view = Assert.Single(window.GetVisualDescendants().OfType<UserControl>(),
                            item => item.IsEffectivelyVisible);
                        var controls = view.GetVisualDescendants().OfType<Control>()
                            .Where(control => control.TemplatedParent is null && control.IsEffectivelyVisible
                                && control is Button or TextBox or ComboBox or ListBox or CheckBox or RadioButton)
                            .ToArray();
                        Assert.NotEmpty(controls);
                        output.WriteLine($"{screen}: {controls.Length} contrôles");
                        foreach (var control in controls)
                        {
                            var peer = ControlAutomationPeer.CreatePeerForElement(control);
                            var name = peer?.GetName();
                            if (string.IsNullOrWhiteSpace(name) || name.StartsWith("Avalonia.Controls.", StringComparison.Ordinal))
                            {
                                failures.Add($"{screen}: {control.GetType().Name} sans nom accessible");
                            }

                            if (control.IsEffectivelyEnabled && control.Focusable
                                && (!control.Focus(NavigationMethod.Tab) || window.FocusManager!.GetFocusedElement() != control))
                            {
                                failures.Add($"{screen}: {control.GetType().Name} ne prend pas le focus clavier");
                            }
                        }
                        var first = controls.FirstOrDefault(control => control.IsEffectivelyEnabled && control.Focusable);
                        if (first is not null && first.Focus(NavigationMethod.Tab))
                        {
                            Press(window, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab);
                            if (window.FocusManager!.GetFocusedElement() == first)
                            {
                                failures.Add($"{screen}: Tab ne déplace pas le focus");
                            }
                        }
                    }
                }
                finally
                {
                    window.Close();
                }

                Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
            }, CancellationToken.None);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData(900, 600)]
    [InlineData(1440, 900)]
    public async Task TabTraversalReachesEverySidebarPage(int width, int height)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-tab-{Guid.NewGuid():N}");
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
                    window.Width = width;
                    window.Height = height;
                    window.Show();
                    Render(window);
                    var sidebar = Assert.Single(window.GetVisualDescendants().OfType<Border>(),
                        border => border.Classes.Contains("sidebar"));
                    var buttons = sidebar.GetVisualDescendants().OfType<Button>()
                        .Where(button => button.IsEffectivelyVisible
                            && (button.Classes.Contains("nav") || button.Classes.Contains("theme-option"))).ToArray();
                    Assert.Equal(11, buttons.Count(button => button.Classes.Contains("nav")));
                    Assert.Equal(width >= 1100 ? 3 : 0, buttons.Count(button => button.Classes.Contains("theme-option")));
                    var visited = new HashSet<Button>();
                    Assert.True(buttons[0].Focus(NavigationMethod.Tab));
                    for (var index = 0; index < 200 && visited.Count < buttons.Length; index++)
                    {
                        if (window.FocusManager!.GetFocusedElement() is Button button && buttons.Contains(button))
                        {
                            visited.Add(button);
                        }
                        Press(window, Key.Tab, RawInputModifiers.None, PhysicalKey.Tab);
                        Dispatcher.UIThread.RunJobs();
                    }

                    Assert.True(visited.Count == buttons.Length, "Pages non atteintes par Tab : "
                        + string.Join(", ", buttons.Except(visited).Select(AutomationProperties.GetName)));
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData(900, 600)]
    [InlineData(1440, 900)]
    public async Task SidebarPagesCanBeActivatedByKeyboard(int width, int height)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-navigation-{Guid.NewGuid():N}");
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
                    window.Width = width;
                    window.Height = height;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    foreach (var (name, page) in new[]
                    {
                        ("Accueil", "Accueil"), ("Catalogue", "Catalogue"), ("Projets", "Projets"),
                        ("Nouveau projet", "Nouveau projet"), ("Préparer mon poste", "Préparer mon poste"),
                        ("Services", "Services"), ("Dépendances", "Dépendances"),
                        ("Terminal FrameForge", "Terminal"), ("Journal d’activité", "Activité"),
                        ("Documentation hors ligne", "Documentation"), ("Paramètres", "Paramètres")
                    })
                    {
                        Render(window);
                        var sidebar = Assert.Single(window.GetVisualDescendants().OfType<Border>(),
                            border => border.Classes.Contains("sidebar"));
                        var button = Assert.Single(sidebar.GetVisualDescendants().OfType<Button>(),
                            candidate => AutomationProperties.GetName(candidate) == name);
                        Assert.True(button.Focus(NavigationMethod.Tab), name);
                        Press(window, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
                        Render(window);
                        Assert.Equal(page, shell.CurrentPage);
                        Assert.Contains("nav-current", button.Classes);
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
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task PagesWithoutSidebarEntryStayReachableFromHeaderShortcuts()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-shortcuts-{Guid.NewGuid():N}");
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
                    window.Width = 1440;
                    window.Height = 900;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    foreach (var (start, name, page) in new[]
                    {
                        ("Projets", "Ouvrir les modèles", "Modèles"),
                        ("Assistant", "Décrire un projet", "Décrire un projet"),
                        ("Assistant", "Nouveau framework", "Nouveau framework"),
                        ("Préparer mon poste", "Outils", "Outils"),
                        ("Préparer mon poste", "Diagnostic", "Diagnostic")
                    })
                    {
                        UiTestApplication.Navigate(shell, start);
                        Render(window);
                        var header = Assert.Single(window.GetVisualDescendants().OfType<Border>(),
                            border => border.Classes.Contains("page-header"));
                        var button = Assert.Single(header.GetVisualDescendants().OfType<Button>(),
                            candidate => candidate.IsEffectivelyVisible && AutomationProperties.GetName(candidate) == name);
                        Assert.True(button.Focus(NavigationMethod.Tab), name);
                        Press(window, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
                        Render(window);
                        Assert.Equal(page, shell.CurrentPage);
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
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task SetupTabsKeepTheNavigationOnMyWorkstationAndSettingsShowOneSection()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-setup-{Guid.NewGuid():N}");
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
                    window.Width = 1440;
                    window.Height = 900;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    UiTestApplication.Navigate(shell, "Outils");
                    Render(window);
                    var tabs = window.GetVisualDescendants().OfType<Button>()
                        .Where(button => button.Classes.Contains("tab") && button.IsEffectivelyVisible).ToArray();
                    Assert.Equal(4, tabs.Length);
                    Assert.Single(tabs, tab => tab.Classes.Contains("tab-current"));
                    Assert.True(shell.IsSetupSection);
                    Assert.Contains(window.GetVisualDescendants().OfType<Button>(),
                        button => button.Classes.Contains("nav-current")
                            && AutomationProperties.GetName(button) == "Préparer mon poste");

                    UiTestApplication.Navigate(shell, "Paramètres");
                    Render(window);
                    var view = Assert.Single(window.GetVisualDescendants().OfType<FrameForge.Desktop.Views.SettingsView>());
                    Assert.Contains(view.GetVisualDescendants().OfType<ComboBox>(),
                        box => AutomationProperties.GetName(box) == "Thème" && box.IsEffectivelyVisible);
                    Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBox>(),
                        box => AutomationProperties.GetName(box) == "Modèle d’IA" && box.IsEffectivelyVisible);
                    shell.SettingsScreen.SelectedSection = "Assistant IA";
                    Render(window);
                    Assert.Contains(view.GetVisualDescendants().OfType<TextBox>(),
                        box => AutomationProperties.GetName(box) == "Modèle d’IA" && box.IsEffectivelyVisible);
                    Assert.DoesNotContain(view.GetVisualDescendants().OfType<ComboBox>(),
                        box => AutomationProperties.GetName(box) == "Thème" && box.IsEffectivelyVisible);
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData(900, 600)]
    [InlineData(1440, 900)]
    public async Task CatalogListPaneAndComparisonBarStayInsideTheContent(int width, int height)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-catalog-{Guid.NewGuid():N}");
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
                    window.Width = width;
                    window.Height = height;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    UiTestApplication.Navigate(shell, "Catalogue");
                    Render(window);
                    var view = Assert.Single(window.GetVisualDescendants().OfType<FrameForge.Desktop.Views.CatalogView>());
                    var list = Assert.Single(view.GetVisualDescendants().OfType<ListBox>(),
                        candidate => AutomationProperties.GetName(candidate) == "Liste des frameworks");
                    Assert.Equal(view.Bounds.Width < 860, view.Classes.Contains("narrow"));
                    var rows = list.GetVisualDescendants().OfType<ListBoxItem>().ToArray();
                    if (view.Bounds.Width < 860)
                    {
                        Assert.DoesNotContain(list.GetVisualDescendants().OfType<Border>(),
                            tag => tag.Classes.Contains("row-meta") && tag.IsEffectivelyVisible);
                    }
                    Assert.True(rows.Length >= 8, "Au moins huit lignes doivent exister.");
                    var scroller = Assert.Single(window.GetVisualDescendants().OfType<ScrollViewer>(),
                        candidate => candidate.Name == "ContentScrollViewer");
                    var visibleRows = rows.Count(row =>
                    {
                        var top = row.TranslatePoint(default, scroller)!.Value.Y;
                        return top >= 0 && top + row.Bounds.Height <= scroller.Bounds.Height;
                    });
                    if (height >= 900)
                    {
                        Assert.True(visibleRows >= 8, $"{visibleRows} ligne(s) visible(s) pour 8 attendues.");
                    }

                    var pane = Assert.Single(view.GetVisualDescendants().OfType<Border>(),
                        candidate => candidate.Classes.Contains("panel") && !candidate.Classes.Contains("compare-bar")
                            && candidate.IsEffectivelyVisible);
                    var paneOrigin = pane.TranslatePoint(default, view)!.Value;
                    Assert.True(paneOrigin.X + pane.Bounds.Width <= view.Bounds.Width + 1, "Le volet déborde du catalogue.");
                    Assert.Contains(view.GetVisualDescendants().OfType<Button>(),
                        button => AutomationProperties.GetName(button) == "Créer un projet avec ce framework"
                            && button.IsEffectivelyVisible);

                    Assert.DoesNotContain(view.GetVisualDescendants().OfType<Border>(),
                        candidate => candidate.Classes.Contains("compare-bar") && candidate.IsEffectivelyVisible);
                    foreach (var card in shell.CatalogScreen.PagedFrameworks.Take(2))
                    {
                        shell.CompareScreen.ToggleComparisonCommand.Execute(card);
                    }

                    Render(window);
                    var compare = Assert.Single(view.GetVisualDescendants().OfType<Button>(),
                        button => AutomationProperties.GetName(button) == "Comparer les frameworks choisis");
                    Assert.True(compare.IsEffectivelyVisible && compare.IsEnabled);
                    Assert.True(compare.Focus(NavigationMethod.Tab));
                    Press(window, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
                    Render(window);
                    Assert.Equal("Comparer", shell.CurrentPage);
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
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
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData(900, 600)]
    [InlineData(1440, 900)]
    public async Task LongProjectAndDependencyDetailsKeepTheirActionsInsideCards(int width, int height)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-details-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "package.json"),
            "{\"dependencies\":{\"" + new string('a', 100) + "\":\"1.0.0\"}}");
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(() =>
            {
                var window = UiTestApplication.CreateWindow(directory);
                try
                {
                    window.Width = width;
                    window.Height = height;
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    var project = new RecentProject(new string('P', 100), "test", directory, DateTimeOffset.UtcNow);
                    shell.ProjectsScreen.SelectedProject = project;
                    shell.DependenciesScreen.SelectedProject = project;
                    shell.DependenciesScreen.SelectedDependency = Assert.Single(shell.DependenciesScreen.Dependencies);
                    foreach (var (page, viewName) in new[]
                    {
                        ("Projets", "ProjectsView"), ("Dépendances", "DependenciesView"),
                        ("Paramètres", "SettingsView")
                    })
                    {
                        UiTestApplication.Navigate(shell, page);
                        Render(window);
                        var view = Assert.Single(window.GetVisualDescendants().OfType<UserControl>(),
                            item => item.GetType().Name == viewName);
                        var buttons = view.GetVisualDescendants().OfType<Button>()
                            .Where(button => button.TemplatedParent is null && button.IsEffectivelyVisible).ToArray();
                        Assert.NotEmpty(buttons);
                        if (page == "Projets")
                        {
                            Assert.Contains(buttons, button => Equals(button.Content, "Actualiser les éditeurs"));
                        }
                        if (page == "Dépendances")
                        {
                            Assert.Contains(buttons, button => Equals(button.Content, "Vérifier sur les sources publiques"));
                        }
                        foreach (var button in buttons)
                        {
                            Assert.False(string.IsNullOrWhiteSpace(ControlAutomationPeer.CreatePeerForElement(button)?.GetName()),
                                $"{page}: bouton sans nom accessible.");
                            var card = button.GetVisualAncestors().OfType<Border>()
                                .FirstOrDefault(border => border.Classes.Contains("card"));
                            if (card is null)
                            {
                                continue;
                            }
                            var cardOrigin = Assert.IsType<Point>(card.TranslatePoint(default, view));
                            Assert.True(cardOrigin.X >= 0 && cardOrigin.X + card.Bounds.Width <= view.Bounds.Width + 1,
                                $"{page}: carte hors du contenu.");
                            var origin = Assert.IsType<Point>(button.TranslatePoint(default, card));
                            Assert.True(origin.X >= 0 && origin.X + button.Bounds.Width <= card.Bounds.Width + 1,
                                $"{page}: {ControlAutomationPeer.CreatePeerForElement(button)?.GetName()} déborde de sa carte.");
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
            TestCleanup.DeleteDirectory(directory);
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
            TestCleanup.DeleteDirectory(directory);
        }
    }

    [Theory]
    [InlineData("Sombre")]
    [InlineData("Clair")]
    [InlineData("Contraste élevé")]
    public async Task DependencyListHasVisibleFocusAndConsentExplainsDataSent(string theme)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-list-focus-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "package.json"),
            """{"dependencies":{"alpha":"1.0.0","beta":"1.0.0"}}""");
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(() =>
            {
                var window = UiTestApplication.CreateWindow(directory, theme);
                try
                {
                    window.Show();
                    var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
                    shell.DependenciesScreen.SelectedProject = new RecentProject(
                        "Projet de test", "test", directory, DateTimeOffset.UtcNow);
                    UiTestApplication.Navigate(shell, "Dépendances");
                    Render(window);
                    var inventoryStatus = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(),
                        text => text.IsEffectivelyVisible && text.Text == shell.DependenciesScreen.InventoryStatus);
                    Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(inventoryStatus));
                    var list = Assert.Single(window.GetVisualDescendants().OfType<ListBox>(),
                        item => AutomationProperties.GetName(item) == "Dépendances déclarées");
                    var items = list.GetVisualDescendants().OfType<ListBoxItem>().ToArray();
                    Assert.Equal(2, items.Length);
                    var item = items[0];
                    Assert.Contains("alpha", ControlAutomationPeer.CreatePeerForElement(item)?.GetName(),
                        StringComparison.Ordinal);
                    Assert.True(item.Focus(NavigationMethod.Tab));
                    Render(window);
                    Assert.Equal(new Thickness(2), item.BorderThickness);
                    Assert.True(Application.Current!.TryGetResource("FocusRingBrush", window.ActualThemeVariant, out var focusBrush));
                    var focusColor = Assert.IsType<SolidColorBrush>(focusBrush).Color;
                    Assert.Equal(focusColor,
                        Assert.IsType<SolidColorBrush>(item.BorderBrush).Color);
                    var origin = Assert.IsType<Point>(item.TranslatePoint(default, window));
                    using var frame = window.CaptureRenderedFrame();
                    Assert.NotNull(frame);
                    using var encoded = new MemoryStream();
                    frame.Save(encoded, new PngBitmapEncoderOptions());
                    using var bitmap = SkiaSharp.SKBitmap.Decode(encoded.ToArray());
                    Assert.NotNull(bitmap);
                    var ringPixels = 0;
                    for (var y = Math.Max(0, (int)origin.Y); y < Math.Min(bitmap.Height, (int)Math.Ceiling(origin.Y + item.Bounds.Height)); y++)
                    {
                        for (var x = Math.Max(0, (int)origin.X); x < Math.Min(bitmap.Width, (int)Math.Ceiling(origin.X + item.Bounds.Width)); x++)
                        {
                            var pixel = bitmap.GetPixel(x, y);
                            if (pixel.Red == focusColor.R && pixel.Green == focusColor.G && pixel.Blue == focusColor.B)
                            {
                                ringPixels++;
                            }
                        }
                    }
                    Assert.True(ringPixels >= 4, "Le contour de focus de la dépendance doit être dessiné.");
                    Press(window, Key.Space, RawInputModifiers.None, PhysicalKey.Space);
                    Assert.Equal("alpha", shell.DependenciesScreen.SelectedDependency?.Name);
                    Press(window, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown);
                    Assert.Equal("beta", shell.DependenciesScreen.SelectedDependency?.Name);
                    var consent = Assert.Single(window.GetVisualDescendants().OfType<CheckBox>(),
                        item => AutomationProperties.GetName(item) == "Autoriser les consultations réseau");
                    Assert.Contains("nom et la version", AutomationProperties.GetHelpText(consent), StringComparison.Ordinal);
                    Assert.Contains("OSV", AutomationProperties.GetHelpText(consent), StringComparison.Ordinal);
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            TestCleanup.DeleteDirectory(directory);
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
