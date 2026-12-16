using Avalonia.Controls;
using Avalonia.Platform.Storage;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Views;

public partial class FrameworkDraftView : UserControl
{
    private static readonly FilePickerFileType RecipeFileType = new("Recette FrameForge")
    {
        Patterns = ["*.json"]
    };

    public FrameworkDraftView()
    {
        InitializeComponent();
    }

    private async void OnExportClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs eventArgs)
    {
        var screen = DataContext as FrameworkDraftScreenViewModel;
        var topLevel = TopLevel.GetTopLevel(this);
        if (screen is null || topLevel is null)
        {
            return;
        }

        try
        {
            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Exporter une recette FrameForge",
                SuggestedFileName = "recette-framework.json",
                DefaultExtension = "json",
                FileTypeChoices = [RecipeFileType]
            });
            if (file is null)
            {
                return;
            }

            if (file.Path is not { IsFile: true } destinationPath)
            {
                screen.ReportRecipePickerError("Seuls les fichiers locaux peuvent recevoir un export.");
                return;
            }

            screen.ExportToPath(destinationPath.LocalPath);
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or InvalidOperationException
                or System.ComponentModel.Win32Exception)
        {
            screen.ReportRecipePickerError(exception.Message);
        }
    }
}
