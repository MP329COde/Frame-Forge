using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Desktop.Services;

namespace FrameForge.Desktop.ViewModels;

public sealed record DocumentationSearchResult(
    DocumentationDocument Document,
    DocumentationSection Section)
{
    public string Label => $"{Document.Title} — {Section.Title}";
}

public sealed partial class DocumentationScreenViewModel : ScreenViewModel
{
    private bool showsExtraDocument;

    [ObservableProperty]
    private DocumentationDocument? selectedDocument;

    [ObservableProperty]
    private DocumentationSection? selectedSection;

    [ObservableProperty]
    private string searchQuery = string.Empty;

    [ObservableProperty]
    private string loadError = string.Empty;

    public DocumentationScreenViewModel(MainWindowViewModel shell)
        : base(shell)
    {
        try
        {
            Documents = OrderForReading(OfflineDocumentation.LoadEmbedded());
            SelectedDocument = Documents.FirstOrDefault(document => document.Path == QuickStartPath)
                ?? Documents.FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            LoadError = $"Impossible de lire la documentation embarquée : {exception.Message}";
        }
    }

    /// <summary>Documents du parcours de lecture, affichés avant les autres dans cet ordre.</summary>
    public static IReadOnlyList<string> GuidePaths { get; } =
    [
        "DEMARRAGE.md", "GLOSSAIRE.md", "ECRANS.md", "CLI.md", "FAQ.md", "DEPANNAGE.md", "CONFIDENTIALITE.md", "PREPARER-MON-POSTE.md",
    ];

    public const string QuickStartPath = "DEMARRAGE.md";

    private static IReadOnlyList<DocumentationDocument> OrderForReading(IReadOnlyList<DocumentationDocument> documents) =>
        documents
            .OrderBy(document => GuidePaths.ToList().IndexOf(document.Path) is var index and >= 0 ? index : int.MaxValue)
            .ThenBy(document => document.Path, StringComparer.Ordinal)
            .ToList()
            .AsReadOnly();

    public override bool IsActive => Shell.IsDocumentationPage;

    public IReadOnlyList<DocumentationDocument> Documents { get; } = [];

    /// <summary>Guides utilisateur seuls ; un autre document n'apparaît que lorsqu'un lien l'ouvre.</summary>
    public IReadOnlyList<DocumentationDocument> ListedDocuments => Documents
        .Where(document => GuidePaths.Contains(document.Path) || document == SelectedDocument)
        .ToList();

    public IReadOnlyList<DocumentationSection> Sections => SelectedDocument?.Sections ?? [];

    public ObservableCollection<DocumentationSearchResult> SearchResults { get; } = [];

    public string DisplayContent => SelectedSection?.Content ?? SelectedDocument?.Content ?? string.Empty;

    public bool HasLoadError => LoadError.Length > 0;

    public bool HasNoDocuments => Documents.Count == 0 && !HasLoadError;

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchQuery);

    public bool HasNoResults => IsSearching && SearchResults.Count == 0;

    [RelayCommand]
    private void OpenSearchResult(DocumentationSearchResult? result)
    {
        if (result is not null && Documents.Contains(result.Document)
                               && result.Document.Sections.Contains(result.Section))
        {
            SelectedDocument = result.Document;
            SelectedSection = result.Section;
        }
    }

    /// <summary>Ouvre un document, et une section si son titre est donné. Retourne faux si la cible n'existe pas.</summary>
    public bool OpenTopic(string documentPath, string? sectionTitle = null)
    {
        var document = Documents.FirstOrDefault(candidate => candidate.Path == documentPath);
        if (document is null)
        {
            return false;
        }

        DocumentationSection? section = null;
        if (sectionTitle is not null)
        {
            section = document.Sections.FirstOrDefault(candidate => candidate.Title == sectionTitle);
            if (section is null)
            {
                return false;
            }
        }

        SearchQuery = string.Empty;
        SelectedDocument = document;
        SelectedSection = section;
        return true;
    }

    /// <summary>Suit un lien Markdown interne du document affiché ; les liens externes ne sont jamais ouverts.</summary>
    [RelayCommand]
    private void OpenLink(string? target)
    {
        if (SelectedDocument is not null && target is not null
            && OfflineDocumentation.ResolveLink(Documents, SelectedDocument, target) is { } resolved)
        {
            SearchQuery = string.Empty;
            SelectedDocument = resolved.Document;
            SelectedSection = resolved.Section;
        }
    }

    [RelayCommand]
    private void OpenGuide(string? documentPath)
    {
        if (documentPath is not null)
        {
            OpenTopic(documentPath);
        }
    }

    [RelayCommand]
    private void ShowWholeDocument() => SelectedSection = null;

    partial void OnSelectedDocumentChanged(DocumentationDocument? value)
    {
        SelectedSection = null;
        // The list only changes when a linked technical document is shown or left.
        var isExtra = value is not null && !GuidePaths.Contains(value.Path);
        if (isExtra || showsExtraDocument)
        {
            showsExtraDocument = isExtra;
            OnPropertyChanged(nameof(ListedDocuments));
            OnPropertyChanged(nameof(SelectedDocument));
        }

        OnPropertyChanged(nameof(Sections));
        OnPropertyChanged(nameof(DisplayContent));
    }

    partial void OnSelectedSectionChanged(DocumentationSection? value) =>
        OnPropertyChanged(nameof(DisplayContent));

    partial void OnSearchQueryChanged(string value)
    {
        SearchResults.Clear();
        var query = value.Trim();
        if (query.Length > 0)
        {
            foreach (var document in Documents.Where(item => GuidePaths.Contains(item.Path)))
            {
                foreach (var section in document.Sections)
                {
                    if (OfflineDocumentation.Contains(section.Content, query)
                        || OfflineDocumentation.Contains(document.Title, query)
                        || OfflineDocumentation.Contains(document.Path, query))
                    {
                        SearchResults.Add(new DocumentationSearchResult(document, section));
                    }
                }
            }
        }

        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(HasNoResults));
    }
}
