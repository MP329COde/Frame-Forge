using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FrameForge.Core;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Views;

public partial class TemplatesView
{
    private static readonly FilePickerFileType PresetFileType = new("Modèle FrameForge")
    {
        Patterns = ["*.json"]
    };

    private TemplatesScreenViewModel? Screen => DataContext as TemplatesScreenViewModel;

    private async void OnImportClicked(object? sender, RoutedEventArgs eventArgs)
    {
        var screen = Screen;
        var topLevel = TopLevel.GetTopLevel(this);
        if (screen is null || topLevel is null)
        {
            return;
        }

        try
        {
            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Importer un modèle FrameForge",
                AllowMultiple = false,
                FileTypeFilter = [PresetFileType]
            });
            if (files.Count == 0)
            {
                return;
            }

            if (files[0].Path is not { IsFile: true } sourcePath)
            {
                screen.ReportFilePickerError("Seuls les fichiers locaux peuvent être importés.");
                return;
            }

            screen.ImportFromPath(sourcePath.LocalPath);
        }
        catch (Exception exception) when (IsFilePickerException(exception))
        {
            screen.ReportFilePickerError(exception.Message);
        }
    }

    private async void OnExportClicked(object? sender, RoutedEventArgs eventArgs)
    {
        var screen = Screen;
        var topLevel = TopLevel.GetTopLevel(this);
        var preset = (sender as Button)?.CommandParameter as ProjectTemplatePreset;
        if (screen is null || topLevel is null || preset is null)
        {
            return;
        }

        try
        {
            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Exporter un modèle FrameForge",
                SuggestedFileName = $"{preset.Id}.json",
                DefaultExtension = "json",
                FileTypeChoices = [PresetFileType]
            });
            if (file is null)
            {
                return;
            }

            if (file.Path is not { IsFile: true } destinationPath)
            {
                screen.ReportFilePickerError("Seuls les fichiers locaux peuvent recevoir un export.");
                return;
            }

            screen.ExportToPath(preset, destinationPath.LocalPath);
        }
        catch (Exception exception) when (IsFilePickerException(exception))
        {
            screen.ReportFilePickerError(exception.Message);
        }
    }

    private static bool IsFilePickerException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or System.ComponentModel.Win32Exception;
}
