using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;
using System.Collections.ObjectModel;
using System.Text;
using System.Text.RegularExpressions;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class FrameworkDraftScreenViewModel : ScreenViewModel
{
    public const int MaximumNameLength = 100;
    public const int MaximumDescriptionLength = 500;
    public const int MaximumLanguageLength = 64;
    public const int MaximumFileContentLength = 64_000;
    public const int MaximumVariableNameLength = 64;
    public const int MaximumVariableValueLength = 16_000;
    public const int MaximumPreviewLength = 128_000;
    public const int MaximumVariableCount = 50;
    public const int MaximumRecipeDraftFiles = 100;

    private static readonly Regex PlaceholderPattern = new(@"\{\{([^{}]*)\}\}", RegexOptions.CultureInvariant);
    private readonly Dictionary<string, string> fileContents = new(StringComparer.Ordinal);
    private readonly LocalFrameworkRecipeStore? recipeStore;
    private string? selectedFilePath;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private string language = string.Empty;

    public IReadOnlyList<string> BaseGenerators { get; } = [".NET Web API", "Application Avalonia", "React / TypeScript"];

    [ObservableProperty]
    private FrameworkRecipeBase? selectedBaseGenerator;

    public string? SelectedBaseGeneratorLabel
    {
        get => SelectedBaseGenerator is { } value ? BaseGenerators[(int)value] : null;
        set => SelectedBaseGenerator = value is null ? null : value switch
        {
            ".NET Web API" => FrameworkRecipeBase.DotnetWebApi,
            "Application Avalonia" => FrameworkRecipeBase.Avalonia,
            "React / TypeScript" => FrameworkRecipeBase.React,
            _ => null
        };
    }

    partial void OnSelectedBaseGeneratorChanged(FrameworkRecipeBase? value)
    {
        MarkDraftChanged();
        OnPropertyChanged(nameof(SelectedBaseGeneratorLabel));
    }

    [ObservableProperty]
    private string filePathInput = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilePathError))]
    private string filePathError = string.Empty;

    [ObservableProperty]
    private string fileStatus = "Aucun fichier dans le brouillon.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContentError))]
    private string contentError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVariableError))]
    private string variableError = string.Empty;

    [ObservableProperty]
    private string variableNameInput = string.Empty;

    [ObservableProperty]
    private string variableValueInput = string.Empty;

    [ObservableProperty]
    private string content = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreviewError))]
    private string previewError = "Ajoutez un chemin de fichier pour afficher un aperçu.";

    [ObservableProperty]
    private string previewContent = string.Empty;

    [ObservableProperty]
    private string recipeStatus = "Le brouillon reste en mémoire : rien n’est encore enregistré ou exporté.";

    [ObservableProperty]
    private bool isSavingRecipe;

    private bool hasSuccessfulTransfer;

    public ObservableCollection<string> Files { get; } = new();

    public ObservableCollection<FrameworkDraftVariableViewModel> Variables { get; } = new();

    public FrameworkDraftScreenViewModel(MainWindowViewModel shell, LocalFrameworkRecipeStore? recipeStore)
        : base(shell)
    {
        this.recipeStore = recipeStore;
    }

    public override bool IsActive => Shell.IsFrameworkDraftPage;

    public string NameError => RequiredFieldError(Name, "Le nom", MaximumNameLength);

    public string DescriptionError => RequiredFieldError(Description, "La description", MaximumDescriptionLength);

    public string LanguageError => RequiredFieldError(Language, "Le langage", MaximumLanguageLength);

    public bool HasNameError => NameError.Length > 0;

    public bool HasDescriptionError => DescriptionError.Length > 0;

    public bool HasLanguageError => LanguageError.Length > 0;

    public bool IsIdentityValid => !HasNameError && !HasDescriptionError && !HasLanguageError;

    public string IdentityStatus => IsIdentityValid
        ? "Identité complète — le framework reste un brouillon ; seule une recette JSON peut être enregistrée."
        : "Complétez les trois champs pour renseigner l’identité du framework.";

    public bool HasFiles => Files.Count > 0;

    public bool HasNoFiles => !HasFiles;

    public bool HasFilePathError => FilePathError.Length > 0;

    public string? SelectedFilePath
    {
        get => selectedFilePath;
        private set
        {
            if (selectedFilePath == value)
            {
                return;
            }

            selectedFilePath = value;
            OnPropertyChanged();
        }
    }

    public bool HasSelectedFile => SelectedFilePath is not null;

    public bool HasContentError => ContentError.Length > 0;

    public bool HasVariableError => VariableError.Length > 0;

    public bool HasPreviewError => PreviewError.Length > 0;

    public bool IsSavingOrExportingRecipe => IsSavingRecipe;

    [RelayCommand]
    private void AddFile()
    {
        var validationError = ValidateRelativeFilePath(FilePathInput);
        if (validationError.Length > 0)
        {
            FilePathError = validationError;
            return;
        }

        if (Files.Contains(FilePathInput, StringComparer.OrdinalIgnoreCase))
        {
            FilePathError = "Ce chemin existe déjà dans le brouillon (sans distinction de majuscules).";
            return;
        }

        Files.Add(FilePathInput);
        fileContents.Add(FilePathInput, string.Empty);
        MarkDraftChanged();
        if (SelectedFilePath is null)
        {
            SetSelectedFile(FilePathInput);
        }

        FilePathInput = string.Empty;
        FilePathError = string.Empty;
        FileStatus = "Chemin ajouté au brouillon en mémoire uniquement.";
        NotifyFileCollectionChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRemoveFile))]
    private void RemoveFile(string? relativePath)
    {
        var index = GetFileIndex(relativePath);
        if (index < 0)
        {
            return;
        }

        if (string.Equals(SelectedFilePath, relativePath, StringComparison.Ordinal))
        {
            StoreCurrentContent();
            fileContents.Remove(relativePath!);
            Files.RemoveAt(index);
            SelectedFilePath = null;
            Content = string.Empty;
            OnPropertyChanged(nameof(HasSelectedFile));
            if (Files.Count > 0)
            {
                SetSelectedFile(Files[Math.Min(index, Files.Count - 1)]);
            }
        }
        else
        {
            fileContents.Remove(relativePath!);
            Files.RemoveAt(index);
        }

        ContentError = string.Empty;
        UpdatePreview();
        MarkDraftChanged();
        FileStatus = "Chemin retiré du brouillon en mémoire.";
        NotifyFileCollectionChanged();
    }

    [RelayCommand(CanExecute = nameof(CanMoveFileUp))]
    private void MoveFileUp(string? relativePath) => MoveFile(relativePath, -1);

    [RelayCommand(CanExecute = nameof(CanMoveFileDown))]
    private void MoveFileDown(string? relativePath) => MoveFile(relativePath, 1);

    [RelayCommand]
    private void SelectFile(string? relativePath)
    {
        if (relativePath is not null && fileContents.ContainsKey(relativePath))
        {
            SetSelectedFile(relativePath);
        }
    }

    [RelayCommand]
    private void AddVariable()
    {
        var nameError = ValidateVariableName(VariableNameInput);
        if (nameError.Length > 0)
        {
            VariableError = nameError;
            return;
        }

        if (Variables.Count >= MaximumVariableCount)
        {
            VariableError = $"Le brouillon ne peut pas contenir plus de {MaximumVariableCount} variables.";
            return;
        }

        if (Variables.Any(variable => string.Equals(variable.Name, VariableNameInput, StringComparison.Ordinal)))
        {
            VariableError = "Une variable portant ce nom existe déjà.";
            return;
        }

        if (VariableValueInput.Length > MaximumVariableValueLength)
        {
            VariableError = $"Une valeur de variable ne peut pas dépasser {MaximumVariableValueLength} caractères.";
            return;
        }

        var variable = new FrameworkDraftVariableViewModel(VariableNameInput, VariableValueInput);
        variable.PropertyChanged += OnVariableChanged;
        Variables.Add(variable);
        MarkDraftChanged();
        VariableNameInput = string.Empty;
        VariableValueInput = string.Empty;
        VariableError = string.Empty;
        UpdatePreview();
    }

    [RelayCommand]
    private void RemoveVariable(string? name)
    {
        var variable = Variables.FirstOrDefault(item => item.Name == name);
        if (variable is null)
        {
            return;
        }

        variable.PropertyChanged -= OnVariableChanged;
        Variables.Remove(variable);
        MarkDraftChanged();
        UpdatePreview();
    }

    public static string ValidateVariableName(string? name)
    {
        if (string.IsNullOrEmpty(name)
            || name.Length > MaximumVariableNameLength
            || !IsValidVariableIdentifier(name))
        {
            return $"Le nom doit commencer par une lettre ou « _ », ne contenir que des lettres ASCII, chiffres ou « _ », et ne pas dépasser {MaximumVariableNameLength} caractères.";
        }

        return string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanSaveRecipe))]
    private void SaveRecipe()
    {
        if (recipeStore is null)
        {
            RecipeStatus = "Le stockage local des recettes est indisponible ; le brouillon reste en mémoire.";
            return;
        }

        IsSavingRecipe = true;
        try
        {
            var recipe = CreateValidatedRecipe();
            recipeStore.Save(recipe);
            Shell.AddSavedPersonalRecipe(recipe);
            hasSuccessfulTransfer = true;
            RecipeStatus = $"Recette « {recipe.Id} » enregistrée localement avec ses fichiers et métadonnées. Les valeurs des variables restent en mémoire.";
        }
        catch (Exception exception) when (IsRecipeOperationException(exception))
        {
            RecipeStatus = $"Impossible d’enregistrer la recette ; le brouillon reste en mémoire : {exception.Message}";
        }
        finally
        {
            IsSavingRecipe = false;
        }
    }

    public void ExportToPath(string destinationPath)
    {
        if (recipeStore is null)
        {
            RecipeStatus = "Le stockage des recettes est indisponible ; le brouillon reste en mémoire.";
            return;
        }

        IsSavingRecipe = true;
        try
        {
            var recipe = CreateValidatedRecipe(allowExistingSavedRecipe: true);
            recipeStore.Export(recipe, destinationPath);
            hasSuccessfulTransfer = true;
            RecipeStatus = $"Recette « {recipe.Id} » exportée avec ses fichiers et métadonnées. Les valeurs des variables restent en mémoire.";
        }
        catch (Exception exception) when (IsRecipeOperationException(exception))
        {
            RecipeStatus = $"Impossible d’exporter la recette ; le brouillon reste en mémoire : {exception.Message}";
        }
        finally
        {
            IsSavingRecipe = false;
        }
    }

    public void ReportRecipePickerError(string message) =>
        RecipeStatus = $"Sélecteur de fichiers indisponible ; le brouillon reste en mémoire : {message}";

    public static string ValidateRelativeFilePath(string? path) =>
        FrameworkRecipeBuilder.ValidateRelativeFilePath(path);

    private static string RequiredFieldError(string value, string label, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return $"{label} est obligatoire.";
        }

        return value.Length > maximumLength
            ? $"{label} ne peut pas dépasser {maximumLength} caractères."
            : string.Empty;
    }

    partial void OnNameChanged(string value) => OnIdentityFieldChanged();

    partial void OnDescriptionChanged(string value) => OnIdentityFieldChanged();

    partial void OnLanguageChanged(string value) => OnIdentityFieldChanged();

    partial void OnContentChanging(string value)
    {
        ContentError = value.Length > MaximumFileContentLength
            ? $"Le contenu ne peut pas dépasser {MaximumFileContentLength} caractères."
            : string.Empty;
    }

    partial void OnContentChanged(string value)
    {
        if (value.Length > MaximumFileContentLength)
        {
            Content = value[..MaximumFileContentLength];
            ContentError = $"Le contenu a été limité à {MaximumFileContentLength} caractères.";
            return;
        }

        StoreCurrentContent();
        MarkDraftChanged();
        UpdatePreview();
    }

    private void OnIdentityFieldChanged()
    {
        MarkDraftChanged();
        OnPropertyChanged(nameof(NameError));
        OnPropertyChanged(nameof(DescriptionError));
        OnPropertyChanged(nameof(LanguageError));
        OnPropertyChanged(nameof(HasNameError));
        OnPropertyChanged(nameof(HasDescriptionError));
        OnPropertyChanged(nameof(HasLanguageError));
        OnPropertyChanged(nameof(IsIdentityValid));
        OnPropertyChanged(nameof(IdentityStatus));
    }

    private bool CanRemoveFile(string? relativePath) => GetFileIndex(relativePath) >= 0;

    private bool CanMoveFileUp(string? relativePath) => GetFileIndex(relativePath) > 0;

    private bool CanMoveFileDown(string? relativePath)
    {
        var index = GetFileIndex(relativePath);
        return index >= 0 && index < Files.Count - 1;
    }

    private int GetFileIndex(string? relativePath) =>
        relativePath is null ? -1 : Files.IndexOf(relativePath);

    private void MoveFile(string? relativePath, int offset)
    {
        var index = GetFileIndex(relativePath);
        var destination = index + offset;
        if (index < 0 || destination < 0 || destination >= Files.Count)
        {
            return;
        }

        Files.Move(index, destination);
        MarkDraftChanged();
        FileStatus = "Ordre des chemins modifié dans le brouillon en mémoire.";
        NotifyFileCollectionChanged();
    }

    private void NotifyFileCollectionChanged()
    {
        OnPropertyChanged(nameof(HasFiles));
        OnPropertyChanged(nameof(HasNoFiles));
        RemoveFileCommand.NotifyCanExecuteChanged();
        MoveFileUpCommand.NotifyCanExecuteChanged();
        MoveFileDownCommand.NotifyCanExecuteChanged();
    }

    private void SetSelectedFile(string path)
    {
        StoreCurrentContent();
        SelectedFilePath = path;
        Content = fileContents[path];
        ContentError = string.Empty;
        OnPropertyChanged(nameof(HasSelectedFile));
        UpdatePreview();
    }

    private void StoreCurrentContent()
    {
        if (SelectedFilePath is not null)
        {
            fileContents[SelectedFilePath] = Content;
        }
    }

    private void OnVariableChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(FrameworkDraftVariableViewModel.Value))
        {
            MarkDraftChanged();
            UpdatePreview();
        }
    }

    private bool CanSaveRecipe() => recipeStore is not null && !IsSavingRecipe;

    private RecipeDefinition CreateValidatedRecipe(bool allowExistingSavedRecipe = false)
    {
        StoreCurrentContent();
        if (HasContentError)
        {
            throw new InvalidDataException(ContentError);
        }

        if (fileContents.Count != Files.Count)
        {
            throw new InvalidDataException("La liste des chemins et les contenus du brouillon ne correspondent pas.");
        }

        var recipe = FrameworkRecipeBuilder.Build(
            Name, Description, Language, SelectedBaseGenerator,
            Files.Select(path => new FrameworkDraftFile(path, fileContents[path])).ToArray(),
            Variables.Select(variable => new RecipeVariable(
                variable.Name, "Variable déclarée dans le brouillon.", true, false)).ToArray());
        var serializedRecipe = RecipeLoader.Serialize(recipe);
        var existingLocalRecipe = recipeStore?.FindById(recipe.Id);
        if (existingLocalRecipe is not null
            && (!allowExistingSavedRecipe
                || !serializedRecipe.AsSpan().SequenceEqual(RecipeLoader.Serialize(existingLocalRecipe))))
        {
            throw new InvalidDataException(
                $"L’identifiant stable « {recipe.Id} » est déjà utilisé par une autre recette locale.");
        }

        return recipe;
    }

    private static bool HasMalformedVariableMarkers(string content)
    {
        var unmatchedContent = PlaceholderPattern.Replace(content, string.Empty);
        if (unmatchedContent.Contains("{{", StringComparison.Ordinal))
        {
            return true;
        }

        var openBraceCount = 0;
        foreach (var character in unmatchedContent)
        {
            if (character == '{')
            {
                openBraceCount++;
            }
            else if (character == '}')
            {
                if (openBraceCount == 0)
                {
                    return true;
                }

                openBraceCount--;
            }
        }

        return false;
    }

    private static bool IsRecipeOperationException(Exception exception) =>
        exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidDataException
            or InvalidOperationException
            or System.Text.Json.JsonException
            or System.Security.SecurityException
            or NotSupportedException;

    private void MarkDraftChanged()
    {
        if (hasSuccessfulTransfer)
        {
            hasSuccessfulTransfer = false;
            RecipeStatus = "Le brouillon a changé ; les modifications restent en mémoire jusqu’au prochain enregistrement ou export.";
        }
    }

    partial void OnIsSavingRecipeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsSavingOrExportingRecipe));
        SaveRecipeCommand.NotifyCanExecuteChanged();
    }

    private void UpdatePreview()
    {
        if (SelectedFilePath is null)
        {
            PreviewContent = string.Empty;
            PreviewError = "Ajoutez un chemin de fichier pour afficher un aperçu.";
            return;
        }

        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var variable in Variables)
        {
            var validationError = ValidateVariableName(variable.Name);
            if (validationError.Length > 0)
            {
                SetPreviewError($"Variable « {variable.Name} » invalide : {validationError}");
                return;
            }

            if (variable.Value.Length > MaximumVariableValueLength)
            {
                SetPreviewError($"La valeur de « {variable.Name} » dépasse la limite autorisée.");
                return;
            }

            variables[variable.Name] = variable.Value;
        }

        var output = new StringBuilder(Math.Min(Content.Length, MaximumPreviewLength));
        var previousIndex = 0;
        foreach (Match match in PlaceholderPattern.Matches(Content))
        {
            var literalLength = match.Index - previousIndex;
            if (output.Length + literalLength > MaximumPreviewLength)
            {
                SetPreviewError($"L’aperçu dépasse la limite de {MaximumPreviewLength} caractères.");
                return;
            }

            output.Append(Content, previousIndex, literalLength);
            var name = match.Groups[1].Value;
            if (!IsValidVariableIdentifier(name))
            {
                SetPreviewError($"Le nom de variable « {name} » dans le contenu est invalide.");
                return;
            }

            if (!variables.TryGetValue(name, out var value))
            {
                SetPreviewError($"La variable « {name} » n’est pas définie.");
                return;
            }

            if (output.Length + value.Length > MaximumPreviewLength)
            {
                SetPreviewError($"L’aperçu dépasse la limite de {MaximumPreviewLength} caractères.");
                return;
            }

            output.Append(value);
            previousIndex = match.Index + match.Length;
        }

        var remainingLength = Content.Length - previousIndex;
        if (output.Length + remainingLength > MaximumPreviewLength)
        {
            SetPreviewError($"L’aperçu dépasse la limite de {MaximumPreviewLength} caractères.");
            return;
        }

        output.Append(Content, previousIndex, remainingLength);
        if (HasMalformedVariableMarkers(Content))
        {
            SetPreviewError("Un marqueur de variable est mal formé ; utilisez {{nom_variable}}.");
            return;
        }

        PreviewContent = output.ToString();
        PreviewError = string.Empty;
    }

    private void SetPreviewError(string error)
    {
        PreviewContent = string.Empty;
        PreviewError = error;
    }

    private static bool IsValidVariableIdentifier(string name) =>
        name.Length > 0
        && (char.IsAsciiLetter(name[0]) || name[0] == '_')
        && name.Skip(1).All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

}
