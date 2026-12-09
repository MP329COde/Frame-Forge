using CommunityToolkit.Mvvm.ComponentModel;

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
}
