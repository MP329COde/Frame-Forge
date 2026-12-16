using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FrameForge.Desktop.Controls;
using FrameForge.Desktop.Design;

namespace FrameForge.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class DesignComponentsTests
{
    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("HighContrast")]
    [Obsolete]
    public async Task CheckedControlsNeverUseTheSystemBlue(string variantName)
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var panel = new StackPanel { Spacing = 8, Margin = new Thickness(16) };
            panel.Children.Add(new CheckBox { IsChecked = true, Content = "Case" });
            panel.Children.Add(new RadioButton { IsChecked = true, Content = "Radio" });
            panel.Children.Add(new ToggleSwitch { IsChecked = true });
            panel.Children.Add(new RuleGauge { Maximum = 10, Value = 7, Width = 200, HorizontalAlignment = HorizontalAlignment.Left });
            var window = new Window
            {
                Width = 320,
                Height = 240,
                Content = panel,
                RequestedThemeVariant = variantName switch
                {
                    "Dark" => ThemeVariant.Dark,
                    "Light" => ThemeVariant.Light,
                    _ => FrameForgeThemeVariants.HighContrast
                }
            };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var encoded = new MemoryStream();
            frame.Save(encoded);
            using var bitmap = SkiaSharp.SKBitmap.Decode(encoded.ToArray());
            var blue = 0;
            var warm = 0;
            for (var y = 0; y < bitmap.Height; y++)
            {
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var pixel = bitmap.GetPixel(x, y);
                    if (pixel.Blue > pixel.Red + 40 && pixel.Blue > 100)
                    {
                        blue++;
                    }
                    if (pixel.Red > pixel.Blue + 80 && pixel.Red > 150)
                    {
                        warm++;
                    }
                }
            }
            Assert.Equal(0, blue);
            Assert.True(warm > 100, $"La braise est absente des contrôles cochés ({warm} pixels).");
        }, CancellationToken.None);
    }

    [Fact]
    public async Task RuleGaugeBoundsItsValueAndNamesItsProgress()
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var gauge = new RuleGauge { Maximum = 8, Value = 12, Graduations = 8 };
            AutomationProperties.SetName(gauge, "Outils prêts");
            var window = new Window { Width = 300, Height = 80, Content = gauge };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(8, gauge.DisplayedValue);
            gauge.Value = double.NaN;
            Assert.Equal(0, gauge.DisplayedValue);
            gauge.Value = 3;
            Assert.Equal(3, gauge.DisplayedValue);
            var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(gauge);
            Assert.Equal(Avalonia.Automation.Peers.AutomationControlType.ProgressBar, peer.GetAutomationControlType());
            Assert.Equal("Outils prêts", peer.GetName());
            var range = Assert.IsAssignableFrom<Avalonia.Automation.Provider.IRangeValueProvider>(peer);
            Assert.Equal(3, range.Value);
            Assert.Equal(8, range.Maximum);
            Assert.Equal(0, range.Minimum);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PrimarySecondaryAndGhostButtonsAreVisuallyDistinct()
    {
        using var session = HeadlessUnitTestSession.StartNew(
            typeof(UiTestApplication), AvaloniaTestIsolationLevel.PerTest);
        await session.Dispatch(() =>
        {
            var primary = new Button { Content = "Créer", Classes = { "primary" } };
            var secondary = new Button { Content = "Annuler", Classes = { "secondary" } };
            var ghost = new Button { Content = "Plus tard", Classes = { "ghost" } };
            var window = new Window { Width = 320, Height = 160, Content = new StackPanel { Children = { primary, secondary, ghost } } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var primaryBackground = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(primary.Background).Color;
            Assert.NotEqual(primaryBackground, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(secondary.Background).Color);
            Assert.Equal(new Thickness(0), ghost.BorderThickness);
            Assert.True(secondary.BorderThickness.Left >= 1);
        }, CancellationToken.None);
    }
}
