using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class TemplatesScreenViewModel : ScreenViewModel
{
    private readonly LocalProjectTemplateStore? store;
    private readonly RecipeCatalog recipes = RecipeCatalog.LoadEmbedded();

    [ObservableProperty]
    private string templateName = string.Empty;

    [ObservableProperty]
    private string status = "Enregistrez les choix de l’assistant pour les réutiliser.";

    [ObservableProperty]
    private bool isBusy;

    public TemplatesScreenViewModel(MainWindowViewModel shell, LocalProjectTemplateStore? store)
        : base(shell)
    {
        this.store = store;
        shell.SavedProjectTemplates.CollectionChanged += HandlePresetsChanged;
        shell.NewProjectScreen.PropertyChanged += HandleNewProjectChanged;
    }

    public override bool IsActive => Shell.IsTemplatesPage;

    public ObservableCollection<ProjectTemplatePreset> Presets => Shell.SavedProjectTemplates;

    public bool HasStore => store is not null;

    public bool HasNoPresets => HasStore && !Shell.HasSavedProjectTemplateError && Presets.Count == 0;

    public void ImportFromPath(string sourcePath)
    {
        if (store is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var imported = store.Import(sourcePath);
            Shell.ReloadSavedProjectTemplates();
            Status = $"Modèle « {imported.Name} » importé.";
        }
        catch (Exception exception) when (IsStoreException(exception))
        {
            Status = $"Impossible d’importer le modèle : {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void ExportToPath(ProjectTemplatePreset? preset, string destinationPath)
    {
        if (store is null || preset is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            store.Export(preset.Id, destinationPath);
            Status = $"Modèle « {preset.Name} » exporté.";
        }
        catch (Exception exception) when (IsStoreException(exception))
        {
            Status = $"Impossible d’exporter le modèle : {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void ReportFilePickerError(string message) =>
        Status = $"Sélecteur de fichiers indisponible : {message}";

    [RelayCommand(CanExecute = nameof(CanSaveCurrentSelection))]
    private void SaveCurrentSelection()
    {
        var selectedTemplate = Shell.NewProjectScreen.SelectedTemplate;
        var name = TemplateName.Trim();
        if (store is null || selectedTemplate is null || name.Length == 0)
        {
            return;
        }

        var recipe = recipes.FindById(selectedTemplate.Framework.Id);
        if (recipe is null)
        {
            Status = "La recette sélectionnée n’est plus disponible ; aucun modèle n’a été enregistré.";
            return;
        }

        try
        {
            store.Save(new ProjectTemplatePreset(
                ProjectTemplatePreset.CurrentSchemaVersion,
                CreatePresetId(name),
                name,
                recipe.Id,
                recipe.Version,
                Array.AsReadOnly(Shell.NewProjectScreen.SelectedModuleIds.ToArray())));
            Shell.ReloadSavedProjectTemplates();
            TemplateName = string.Empty;
            Status = $"Modèle « {name} » enregistré localement.";
        }
        catch (Exception exception) when (IsStoreException(exception))
        {
            Status = $"Impossible d’enregistrer le modèle : {exception.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanManagePreset))]
    private void UsePreset(ProjectTemplatePreset? preset)
    {
        if (preset is not null)
        {
            var currentPreset = Presets.FirstOrDefault(item =>
                string.Equals(item.Id, preset.Id, StringComparison.OrdinalIgnoreCase));
            if (currentPreset is not null)
            {
                Shell.UseSavedProjectTemplateCommand.Execute(currentPreset);
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanManagePreset))]
    private void DuplicatePreset(ProjectTemplatePreset? preset)
    {
        if (store is null || preset is null)
        {
            return;
        }

        try
        {
            var duplicate = preset with
            {
                Id = CreateDuplicateId(preset.Id),
                Name = CreateDuplicateName(preset.Name)
            };
            store.Save(duplicate);
            Shell.ReloadSavedProjectTemplates();
            Status = $"Modèle dupliqué sous « {duplicate.Name} ».";
        }
        catch (Exception exception) when (IsStoreException(exception))
        {
            Status = $"Impossible de dupliquer le modèle : {exception.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanMovePresetUp))]
    private void MovePresetUp(ProjectTemplatePreset? preset) =>
        MovePreset(preset, -1);

    [RelayCommand(CanExecute = nameof(CanMovePresetDown))]
    private void MovePresetDown(ProjectTemplatePreset? preset) =>
        MovePreset(preset, 1);

    [RelayCommand(CanExecute = nameof(CanManagePreset))]
    private async Task DeletePresetAsync(ProjectTemplatePreset? preset)
    {
        if (store is null || preset is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            bool confirmed;
            try
            {
                confirmed = await Shell.RequestConfirmationAsync(new ConfirmationRequest(
                    "Supprimer le modèle local ?",
                    $"Seul le modèle « {preset.Name} » sera retiré. Aucun projet existant ni fichier de projet ne sera supprimé.",
                    "Supprimer"));
            }
            catch (Exception exception) when (
                exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                Status = $"Confirmation impossible : {exception.Message}";
                return;
            }

            if (!confirmed)
            {
                Status = "Suppression non confirmée ; le modèle est conservé.";
                return;
            }

            if (!store.Delete(preset.Id))
            {
                Status = "Le modèle n’existe plus dans le stockage local.";
                return;
            }

            Shell.ReloadSavedProjectTemplates();
            Status = $"Modèle « {preset.Name} » supprimé.";
        }
        catch (Exception exception) when (IsStoreException(exception))
        {
            Status = $"Impossible de supprimer le modèle : {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanSaveCurrentSelection() =>
        store is not null
            && !IsBusy
            && Shell.NewProjectScreen.SelectedTemplate is not null
            && !string.IsNullOrWhiteSpace(TemplateName)
            && TemplateName.Trim().Length <= 100;

    private bool CanManagePreset(ProjectTemplatePreset? preset) =>
        store is not null
            && !IsBusy
            && GetPresetIndex(preset) >= 0;

    private bool CanMovePresetUp(ProjectTemplatePreset? preset) =>
        CanManagePreset(preset) && GetPresetIndex(preset) > 0;

    private bool CanMovePresetDown(ProjectTemplatePreset? preset) =>
        CanManagePreset(preset) && GetPresetIndex(preset) < Presets.Count - 1;

    private void MovePreset(ProjectTemplatePreset? preset, int offset)
    {
        if (store is null || preset is null)
        {
            return;
        }

        try
        {
            var orderedPresets = Presets.ToList();
            var currentIndex = orderedPresets.FindIndex(item =>
                string.Equals(item.Id, preset.Id, StringComparison.OrdinalIgnoreCase));
            var targetIndex = currentIndex + offset;
            if (currentIndex < 0 || targetIndex < 0 || targetIndex >= orderedPresets.Count)
            {
                return;
            }

            (orderedPresets[currentIndex], orderedPresets[targetIndex]) =
                (orderedPresets[targetIndex], orderedPresets[currentIndex]);
            store.SetOrder(orderedPresets.Select(item => item.Id).ToArray());
            Shell.ReloadSavedProjectTemplates();
            Status = $"Ordre des modèles mis à jour : « {preset.Name} ».";
        }
        catch (Exception exception) when (IsStoreException(exception))
        {
            Status = $"Impossible de modifier l’ordre des modèles : {exception.Message}";
        }
    }

    private int GetPresetIndex(ProjectTemplatePreset? preset)
    {
        if (preset is null)
        {
            return -1;
        }

        for (var index = 0; index < Presets.Count; index++)
        {
            if (string.Equals(Presets[index].Id, preset.Id, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsStoreException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException
            or System.Text.Json.JsonException;

    private static string CreatePresetId(string name)
    {
        var normalized = name.Normalize(NormalizationForm.FormD);
        var slug = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(character))
            {
                slug.Append(char.ToLowerInvariant(character));
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var result = slug.ToString().Trim('-');
        if (result.Length == 0)
        {
            result = "modele";
        }

        return result.Length <= 63 ? result : result[..63].TrimEnd('-');
    }

    private string CreateDuplicateId(string id)
    {
        var suffix = "-copie";
        var stem = id[..Math.Min(id.Length, 63 - suffix.Length)].TrimEnd('-');
        var candidate = $"{stem}{suffix}";
        var number = 2;
        while (store?.FindById(candidate) is not null)
        {
            var numberedSuffix = $"-copie-{number++}";
            stem = id[..Math.Min(id.Length, 63 - numberedSuffix.Length)].TrimEnd('-');
            candidate = $"{stem}{numberedSuffix}";
        }

        return candidate;
    }

    private static string CreateDuplicateName(string name)
    {
        const string suffix = " (copie)";
        var length = Math.Min(name.Length, 100 - suffix.Length);
        return $"{name[..length].TrimEnd()}{suffix}";
    }

    partial void OnTemplateNameChanged(string value) =>
        SaveCurrentSelectionCommand.NotifyCanExecuteChanged();

    partial void OnIsBusyChanged(bool value) =>
        NotifyCommands();

    private void HandlePresetsChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        OnPropertyChanged(nameof(HasNoPresets));
        NotifyCommands();
    }

    private void HandleNewProjectChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(NewProjectScreenViewModel.SelectedTemplate))
        {
            SaveCurrentSelectionCommand.NotifyCanExecuteChanged();
        }
    }

    private void NotifyCommands()
    {
        SaveCurrentSelectionCommand.NotifyCanExecuteChanged();
        UsePresetCommand.NotifyCanExecuteChanged();
        DuplicatePresetCommand.NotifyCanExecuteChanged();
        DeletePresetCommand.NotifyCanExecuteChanged();
        MovePresetUpCommand.NotifyCanExecuteChanged();
        MovePresetDownCommand.NotifyCanExecuteChanged();
    }
}
