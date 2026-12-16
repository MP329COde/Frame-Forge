using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Desktop.ViewModels;
using FrameForge.Desktop.Views;

namespace FrameForge.Desktop.Tests;

/// <summary>Sur la Documentation, la page est fixe : navigation et texte défilent chacun de leur côté.</summary>
[Collection("Avalonia UI")]
public sealed class DocumentationScrollTests
{
    [Theory]
    [InlineData(900, 600)]
    [InlineData(1200, 800)]
    public async Task NavigationAndTextScrollSeparatelyAndASectionStartsAtTheTop(int width, int height)
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-docs-{Guid.NewGuid():N}");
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
                    var page = window.GetVisualDescendants().OfType<ScrollViewer>()
                        .Single(candidate => candidate.Name == "ContentScrollViewer");

                    UiTestApplication.Navigate(shell, "Documentation");
                    Render(window);

                    var view = Assert.Single(window.GetVisualDescendants().OfType<DocumentationView>());
                    var scrollers = view.GetVisualDescendants().OfType<ScrollViewer>().ToArray();
                    var navigation = scrollers.Single(candidate => candidate.Name == "NavigationScroll");
                    var reader = scrollers.Single(candidate => candidate.Name == "ReaderScroll");
                    Assert.True(page.Extent.Height <= page.Viewport.Height + 1, "La page entière défile encore.");
                    Assert.True(navigation.Extent.Height > navigation.Viewport.Height);
                    Assert.True(reader.Extent.Height > reader.Viewport.Height);
                    Assert.True(reader.Viewport.Height > 0 && reader.Viewport.Height < page.Bounds.Height);

                    reader.Offset = new Vector(0, 200);
                    Render(window);
                    Assert.Equal(0, navigation.Offset.Y);
                    shell.DocumentationScreen.SelectedSection = shell.DocumentationScreen.Sections[1];
                    Render(window);
                    Assert.Equal(0, reader.Offset.Y);

                    UiTestApplication.Navigate(shell, "Paramètres");
                    Render(window);
                    Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, page.VerticalScrollBarVisibility);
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

    private static void Render(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.InvalidateMeasure();
        window.Measure(window.Bounds.Size);
        window.Arrange(new Rect(window.Bounds.Size));
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        Dispatcher.UIThread.RunJobs();
    }
}
