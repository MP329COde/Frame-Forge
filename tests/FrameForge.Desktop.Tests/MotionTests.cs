using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Desktop.Design;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Desktop.Views;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class MotionTests
{
    private static async Task WithStorageAsync(Func<string, Task> body)
    {
        var storage = Path.Combine(Path.GetTempPath(), $"frameforge-motion-{Guid.NewGuid():N}");
        try
        {
            using var session = HeadlessUnitTestSession.StartNew(
                typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
            await session.Dispatch(async () => await body(storage), CancellationToken.None);
        }
        finally
        {
            if (Directory.Exists(storage))
            {
                TestCleanup.DeleteDirectory(storage);
            }
        }
    }

    private static T Resource<T>(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value), key);
        return Assert.IsType<T>(value);
    }

    [Fact]
    public async Task MotionTokensAreExposedAsResourcesWithConsistentScale()
    {
        await WithStorageAsync(_ =>
        {
            var fast = Resource<TimeSpan>("DurationFast");
            var baseDuration = Resource<TimeSpan>("DurationBase");
            var slow = Resource<TimeSpan>("DurationSlow");
            Assert.True(TimeSpan.Zero < fast && fast < baseDuration && baseDuration < slow);
            Assert.True(slow <= TimeSpan.FromMilliseconds(400), "Une transition d'interface reste courte.");
            Assert.Equal(TimeSpan.FromMilliseconds(40), Resource<TimeSpan>("DurationStagger"));
            Assert.Equal(TimeSpan.FromMilliseconds(240), Resource<TimeSpan>("DurationSplash"));
            Assert.IsType<Avalonia.Animation.Easings.SplineEasing>(Resource<object>("EaseStandard"));
            Assert.IsType<Avalonia.Animation.Easings.SplineEasing>(Resource<object>("EaseExit"));
            Assert.IsType<Avalonia.Animation.Easings.SplineEasing>(Resource<object>("EaseEmphasized"));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task StaggerDelayIsCappedSoLongListsNeverWaitMoreThanEightSteps()
    {
        await WithStorageAsync(_ =>
        {
            Assert.Equal(TimeSpan.Zero, Motion.StaggerDelay(0));
            Assert.Equal(TimeSpan.FromMilliseconds(120), Motion.StaggerDelay(3));
            var cap = TimeSpan.FromMilliseconds(40 * Motion.MaximumStaggeredItems);
            Assert.Equal(cap, Motion.StaggerDelay(8));
            Assert.Equal(cap, Motion.StaggerDelay(500));
            Assert.Equal(TimeSpan.Zero, Motion.StaggerDelay(-3));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task MotionStylesAreLoadedAndOnlyActiveWhenMotionIsNotReduced()
    {
        await WithStorageAsync(storage =>
        {
            var window = UiTestApplication.CreateWindow(storage, "Sombre", reduceMotion: false);
            window.Width = 1440;
            window.Height = 900;
            window.Show();
            var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
            Dispatcher.UIThread.RunJobs();

            var sidebar = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("sidebar"));
            Assert.NotNull(sidebar.Transitions);
            Assert.Contains(sidebar.Transitions!.OfType<DoubleTransition>(), transition => transition.Property == Layoutable.WidthProperty);
            var presenter = window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("nav"))
                .GetVisualDescendants().OfType<ContentPresenter>().First();
            Assert.NotNull(presenter.Transitions);
            Assert.Contains(presenter.Transitions!.OfType<BrushTransition>(), transition => transition.Property == TemplatedControl.BackgroundProperty);

            shell.ReduceMotion = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(shell.EffectiveReduceMotion);
            Assert.Null(sidebar.Transitions);
            Assert.Null(presenter.Transitions);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task SystemPreferenceAloneReducesMotionButIsNotPersisted()
    {
        await WithStorageAsync(storage =>
        {
            var window = UiTestApplication.CreateWindow(storage, "Sombre", reduceMotion: false);
            var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
            window.Show();
            Assert.False(shell.EffectiveReduceMotion);
            shell.SystemReducesMotion = true;
            Assert.True(shell.EffectiveReduceMotion);
            Assert.False(shell.ReduceMotion);
            Assert.Contains(Motion.ReduceMotionClass, window.Classes);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData("1\n", true)]
    [InlineData("true", true)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void SystemPreferenceOutputIsParsed(string? output, bool expected) =>
        Assert.Equal(expected, SystemMotionPreference.ParseDefaultsOutput(output));

    [Fact]
    public async Task ScreensAreMarkedForTransitionsAndListsAreStaggeredWhenMotionIsOn()
    {
        await WithStorageAsync(async storage =>
        {
            var window = UiTestApplication.CreateWindow(storage, "Sombre", reduceMotion: false);
            window.Width = 1440;
            window.Height = 900;
            window.Show();
            var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
            Dispatcher.UIThread.RunJobs();

            var screens = window.GetVisualDescendants().OfType<UserControl>()
                .Where(control => control.GetType().Namespace == "FrameForge.Desktop.Views"
                    && control.GetType().Name.EndsWith("View", StringComparison.Ordinal)
                    && control.GetType().Name != "FrameworkPreviewView")
                .ToArray();
            Assert.True(screens.Length >= 17);
            Assert.All(screens, screen => Assert.Contains("screen", screen.Classes));

            UiTestApplication.Navigate(shell, "Catalogue");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            var catalog = window.GetVisualDescendants().OfType<ItemsControl>()
                .First(items => Motion.GetStagger(items) && items.ItemCount > 0);
            var container = Assert.IsAssignableFrom<Control>(catalog.ContainerFromIndex(0));
            Assert.IsType<TranslateTransform>(container.RenderTransform);
            window.Close();
        });
    }

    [Fact]
    public async Task ListsAreNotStaggeredWhenMotionIsReduced()
    {
        await WithStorageAsync(async storage =>
        {
            var window = UiTestApplication.CreateWindow(storage, "Sombre");
            window.Width = 1440;
            window.Height = 900;
            window.Show();
            var shell = Assert.IsType<MainWindowViewModel>(window.DataContext);
            UiTestApplication.Navigate(shell, "Catalogue");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            var catalog = window.GetVisualDescendants().OfType<ItemsControl>()
                .First(items => Motion.GetStagger(items) && items.ItemCount > 0);
            var container = Assert.IsAssignableFrom<Control>(catalog.ContainerFromIndex(0));
            Assert.Null(container.RenderTransform);
            window.Close();
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartupShowsSplashThenUsableMainWindowAndSplashDisappears(bool reduceMotion)
    {
        await WithStorageAsync(async storage =>
        {
            var splash = new SplashWindow();
            splash.Classes.Set(Motion.ReduceMotionClass, reduceMotion);
            splash.Show();
            Assert.True(splash.IsVisible);
            Window? activated = null;
            var initialized = false;

            var main = await StartupSequence.RunAsync(
                splash,
                () =>
                {
                    initialized = true;
                    return Task.FromResult<Window>(UiTestApplication.CreateWindow(storage, "Sombre", reduceMotion: reduceMotion));
                },
                window => activated = window);

            Assert.True(initialized);
            Assert.Same(main, activated);
            Assert.True(main.IsVisible);
            Assert.True(main.IsEnabled);
            var shell = Assert.IsType<MainWindowViewModel>(main.DataContext);
            Assert.True(shell.NavigateToSettingsCommand.CanExecute(null));
            shell.NavigateToSettingsCommand.Execute(null);
            Assert.True(shell.IsSettingsPage);
            Assert.False(splash.IsVisible, "L'écran d'ouverture doit avoir disparu.");
            main.Close();
        });
    }

    [Fact]
    public async Task StartupWaitsOnlyTheRealInitializationBeyondTheAntiFlickerMinimum()
    {
        await WithStorageAsync(async storage =>
        {
            var splash = new SplashWindow();
            splash.Classes.Set(Motion.ReduceMotionClass, true);
            splash.Show();
            var started = System.Diagnostics.Stopwatch.StartNew();
            var main = await StartupSequence.RunAsync(
                splash,
                () => Task.FromResult<Window>(UiTestApplication.CreateWindow(storage)),
                _ => { },
                TimeSpan.Zero);
            Assert.True(started.Elapsed < TimeSpan.FromSeconds(5));
            Assert.False(splash.IsVisible);
            main.Close();
        });
    }

    [Fact]
    public async Task StartupClosesSplashAndRethrowsWhenInitializationFails()
    {
        await WithStorageAsync(async _ =>
        {
            var splash = new SplashWindow();
            splash.Show();
            await Assert.ThrowsAsync<InvalidOperationException>(() => StartupSequence.RunAsync(
                splash, () => throw new InvalidOperationException("échec"), _ => { }));
            Assert.False(splash.IsVisible);
        });
    }
}
