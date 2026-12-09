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
            Documents = OfflineDocumentation.LoadEmbedded();
            SelectedDocument = Documents.FirstOrDefault(document => document.Path == "CLI.md")
                ?? Documents.FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            LoadError = $"Impossible de lire la documentation embarquée : {exception.Message}";
        }
    }

    public override bool IsActive => Shell.IsDocumentationPage;

    public IReadOnlyList<DocumentationDocument> Documents { get; } = [];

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

    [RelayCommand]
    private void ShowWholeDocument() => SelectedSection = null;

    partial void OnSelectedDocumentChanged(DocumentationDocument? value)
    {
        SelectedSection = null;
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
            foreach (var document in Documents)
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
