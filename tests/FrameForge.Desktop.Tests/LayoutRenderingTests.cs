using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class LayoutRenderingTests
{
    [Fact]
    public async Task HidingAnEntryAndAHomeBlockRemovesThemFromTheWindow()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), $"frameforge-ui-layout-{Guid.NewGuid():N}");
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
                    Dispatcher.UIThread.RunJobs();
                    var terminal = window.GetVisualDescendants().OfType<Button>()
                        .Single(button => AutomationProperties.GetName(button) == "Terminal FrameForge");
                    var title = window.GetVisualDescendants().OfType<TextBlock>()
                        .Single(text => text.Text == "Que voulez-vous construire ?");
                    Assert.True(terminal.IsEffectivelyVisible);
                    Assert.True(title.IsEffectivelyVisible);

                    shell.SidebarLayoutOptions.Single(option => option.Key == "nav.terminal").IsShown = false;
                    shell.HomeLayoutOptions.Single(option => option.Key == "home.describe").IsShown = false;
                    Dispatcher.UIThread.RunJobs();

                    Assert.False(terminal.IsEffectivelyVisible);
                    Assert.False(title.IsEffectivelyVisible);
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
}
