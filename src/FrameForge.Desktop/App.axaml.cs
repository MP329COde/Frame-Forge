using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FrameForge.Core;
using FrameForge.Desktop.ViewModels;
using System.Text.Json;

namespace FrameForge.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var (catalog, error) = LoadCatalog();
            desktop.MainWindow = new MainWindow(new MainWindowViewModel(catalog, error));
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static (FrameworkCatalog? Catalog, string? Error) LoadCatalog()
    {
        var catalogPath = Path.Combine(AppContext.BaseDirectory, "catalog", "frameworks.json");
        try
        {
            using var stream = File.OpenRead(catalogPath);
            return (FrameworkCatalog.Load(stream), null);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException)
        {
            return (null, $"Le catalogue local est indisponible. Vérifiez le fichier catalog/frameworks.json. Détail : {exception.Message}");
        }
    }
}
