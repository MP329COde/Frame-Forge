using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class FrameworkDraftScreenViewModel : ScreenViewModel
{
    public const int MaximumNameLength = 100;
    public const int MaximumDescriptionLength = 500;
    public const int MaximumLanguageLength = 64;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private string language = string.Empty;

    [ObservableProperty]
    private string filePathInput = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilePathError))]
    private string filePathError = string.Empty;

    [ObservableProperty]
    private string fileStatus = "Aucun fichier dans le brouillon.";

    public ObservableCollection<string> Files { get; } = new();

    public FrameworkDraftScreenViewModel(MainWindowViewModel shell)
        : base(shell)
    {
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
        ? "Identité complète — ce brouillon n’est pas encore enregistré."
        : "Complétez les trois champs pour renseigner l’identité du framework.";

    public bool HasFiles => Files.Count > 0;

    public bool HasNoFiles => !HasFiles;

    public bool HasFilePathError => FilePathError.Length > 0;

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

        Files.RemoveAt(index);
        FileStatus = "Chemin retiré du brouillon en mémoire.";
        NotifyFileCollectionChanged();
    }

    [RelayCommand(CanExecute = nameof(CanMoveFileUp))]
    private void MoveFileUp(string? relativePath) => MoveFile(relativePath, -1);

    [RelayCommand(CanExecute = nameof(CanMoveFileDown))]
    private void MoveFileDown(string? relativePath) => MoveFile(relativePath, 1);

    public static string ValidateRelativeFilePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "Saisissez un chemin de fichier relatif.";
        }

        if (path[0] is '/' or '\\'
            || (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':'))
        {
            return "Le chemin doit être relatif, sans racine ni lettre de lecteur.";
        }

        var segments = path.Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0)
            {
                return "Le chemin ne peut pas contenir de segment vide.";
            }

            if (segment is "." or "..")
            {
                return "Les segments « . » et « .. » ne sont pas autorisés.";
            }

            if (segment[^1] == '.' || char.IsWhiteSpace(segment[^1]))
            {
                return "Un segment ne peut pas se terminer par un point ou un espace.";
            }

            if (segment.Any(character =>
                    char.IsControl(character)
                    || character is ':' or '*' or '?' or '"' or '<' or '>' or '|' or '\\'))
            {
                return "Le chemin contient un caractère interdit sur un système pris en charge.";
            }

            var deviceName = segment.Split('.')[0];
            if (IsReservedDeviceName(deviceName))
            {
                return "Ce chemin utilise un nom de périphérique réservé sur Windows.";
            }
        }

        return string.Empty;
    }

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

    private void OnIdentityFieldChanged()
    {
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

    private static bool IsReservedDeviceName(string name)
    {
        var upperName = name.ToUpperInvariant();
        return upperName is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (upperName.Length == 4
                && (upperName.StartsWith("COM", StringComparison.Ordinal)
                    || upperName.StartsWith("LPT", StringComparison.Ordinal))
                && upperName[3] is >= '1' and <= '9');
    }
}
