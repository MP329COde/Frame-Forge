using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class CatalogScreenViewModel : ScreenViewModel
{
    private const int PageSize = 12;

    private readonly FrameworkCatalog? catalog;
    private int pageNumber = 1;

    [ObservableProperty]
    private string searchQuery = string.Empty;

    [ObservableProperty]
    private string selectedCategory = "Toutes";

    [ObservableProperty]
    private string selectedLanguage = "Tous";

    [ObservableProperty]
    private bool showFavoritesOnly;

    [ObservableProperty]
    private string selectedCatalogSort = "Ordre du catalogue";

    [ObservableProperty]
    private bool isCatalogGridView = true;

    public CatalogScreenViewModel(MainWindowViewModel shell, FrameworkCatalog? catalog)
        : base(shell)
    {
        this.catalog = catalog;
        FilteredFrameworks = new ObservableCollection<FrameworkCardViewModel>();
        PagedFrameworks = new ObservableCollection<FrameworkCardViewModel>();
        CategoryFilters = new ObservableCollection<CatalogFilterOptionViewModel>();
        LanguageFilters = new ObservableCollection<CatalogFilterOptionViewModel>();
        RefreshCatalogOptions();
    }

    public void RefreshCatalogOptions()
    {
        CategoryOptions = Array.AsReadOnly(new[] { "Toutes" }.Concat(catalog?.Frameworks
            .Select(framework => framework.Category)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(category => category, StringComparer.CurrentCultureIgnoreCase)
            .ToArray() ?? Array.Empty<string>()).ToArray());
        LanguageOptions = Array.AsReadOnly(new[] { "Tous" }.Concat(catalog?.Frameworks
            .SelectMany(framework => SplitLanguages(framework.Language))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(language => language, StringComparer.CurrentCultureIgnoreCase)
            .ToArray() ?? Array.Empty<string>()).ToArray());
        CategoryFilters.Clear();
        foreach (var category in CategoryOptions)
        {
            CategoryFilters.Add(new CatalogFilterOptionViewModel(
                category, () => SelectedCategory = category, category == SelectedCategory));
        }
        LanguageFilters.Clear();
        foreach (var language in LanguageOptions)
        {
            LanguageFilters.Add(new CatalogFilterOptionViewModel(
                language, () => SelectedLanguage = language, language == SelectedLanguage));
        }
        OnPropertyChanged(nameof(CategoryOptions));
        OnPropertyChanged(nameof(LanguageOptions));
    }

    public override bool IsActive => Shell.IsCatalogPage;

    public ObservableCollection<FrameworkCardViewModel> FilteredFrameworks { get; }

    public ObservableCollection<FrameworkCardViewModel> PagedFrameworks { get; }

    public IReadOnlyList<string> CategoryOptions { get; private set; } = [];

    public IReadOnlyList<string> LanguageOptions { get; private set; } = [];

    public ObservableCollection<CatalogFilterOptionViewModel> CategoryFilters { get; }

    public ObservableCollection<CatalogFilterOptionViewModel> LanguageFilters { get; }

    public string? CatalogError => Shell.CatalogError;

    public bool HasCatalogError => Shell.HasCatalogError;

    public bool HasCatalog => catalog is not null;

    public int FavoriteCount => Shell.FavoriteCount;

    public IReadOnlyList<string> CatalogSortOptions { get; } =
        Array.AsReadOnly(new[] { "Ordre du catalogue", "Nom : A à Z", "Nom : Z à A" });

    public int CatalogResultCount => FilteredFrameworks.Count;

    public int CatalogPageNumber => pageNumber;

    public int CatalogPageCount => (CatalogResultCount + PageSize - 1) / PageSize;

    public IReadOnlyList<CatalogPageButtonViewModel> CatalogPages =>
        Enumerable.Range(Math.Max(1, CatalogPageNumber - 2),
                Math.Max(0, Math.Min(CatalogPageCount, CatalogPageNumber + 2) - Math.Max(1, CatalogPageNumber - 2) + 1))
            .Concat(CatalogPageCount > 0 ? [1, CatalogPageCount] : Array.Empty<int>())
            .Distinct()
            .Order()
            .Select(number => new CatalogPageButtonViewModel(
                number,
                number == CatalogPageNumber,
                GoToCatalogPageCommand))
            .ToArray();

    public string CatalogPageStatus => CatalogPageCount == 0
        ? "0 résultat · Page 0 / 0"
        : $"{CatalogResultCount} résultat(s) · Page {CatalogPageNumber} / {CatalogPageCount}";

    public bool IsCatalogListView => !IsCatalogGridView;

    public int CatalogColumns => IsCatalogGridView ? 3 : 1;

    public double CatalogCardMinHeight => IsCatalogGridView ? 190 : 0;

    public bool HasNoSearchResults =>
        catalog is not null
        && (ShowFavoritesOnly || !string.IsNullOrWhiteSpace(SearchQuery)
            || SelectedCategory != "Toutes" || SelectedLanguage != "Tous")
        && FilteredFrameworks.Count == 0;

    public FrameworkCardViewModel? FindFrameworkCard(string frameworkId)
    {
        var framework = catalog?.Frameworks.FirstOrDefault(item =>
            string.Equals(item.Id, frameworkId, StringComparison.Ordinal));
        return framework is null ? null : Shell.CreateFrameworkCard(framework);
    }

    [RelayCommand]
    private void ToggleFavoritesOnly() => ShowFavoritesOnly = !ShowFavoritesOnly;

    [RelayCommand]
    private void ResetCatalogFilters()
    {
        SearchQuery = string.Empty;
        SelectedCategory = "Toutes";
        SelectedLanguage = "Tous";
        ShowFavoritesOnly = false;
    }

    [RelayCommand]
    private void ShowCatalogGrid() => IsCatalogGridView = true;

    [RelayCommand]
    private void ShowCatalogList() => IsCatalogGridView = false;

    [RelayCommand(CanExecute = nameof(CanGoToPreviousCatalogPage))]
    private void PreviousCatalogPage()
    {
        if (!CanGoToPreviousCatalogPage())
        {
            return;
        }

        pageNumber--;
        RefreshCatalogPage();
    }

    [RelayCommand(CanExecute = nameof(CanGoToNextCatalogPage))]
    private void NextCatalogPage()
    {
        if (!CanGoToNextCatalogPage())
        {
            return;
        }

        pageNumber++;
        RefreshCatalogPage();
    }

    [RelayCommand]
    private void GoToCatalogPage(CatalogPageButtonViewModel? page)
    {
        if (page is null || page.PageNumber < 1 || page.PageNumber > CatalogPageCount)
        {
            return;
        }

        pageNumber = page.PageNumber;
        RefreshCatalogPage();
    }

    public void RefreshFrameworks(bool resetPage = false)
    {
        FilteredFrameworks.Clear();
        if (catalog is not null)
        {
            var matches = catalog.Search(SearchQuery)
                .Where(framework => SelectedCategory == "Toutes"
                    || string.Equals(framework.Category, SelectedCategory, StringComparison.CurrentCultureIgnoreCase))
                .Where(framework => SelectedLanguage == "Tous"
                    || SplitLanguages(framework.Language).Contains(SelectedLanguage, StringComparer.CurrentCultureIgnoreCase))
                .Where(framework => !ShowFavoritesOnly || Shell.IsFrameworkFavorite(framework.Id));

            matches = SelectedCatalogSort switch
            {
                "Nom : A à Z" => matches.OrderBy(framework => framework.Name, StringComparer.CurrentCultureIgnoreCase),
                "Nom : Z à A" => matches.OrderByDescending(framework => framework.Name, StringComparer.CurrentCultureIgnoreCase),
                _ => matches
            };

            foreach (var framework in matches)
            {
                FilteredFrameworks.Add(Shell.CreateFrameworkCard(framework));
            }
        }

        pageNumber = resetPage ? 1 : Math.Min(pageNumber, Math.Max(1, CatalogPageCount));
        OnPropertyChanged(nameof(CatalogResultCount));
        OnPropertyChanged(nameof(CatalogPageCount));
        OnPropertyChanged(nameof(HasNoSearchResults));
        RefreshCatalogPage();
    }

    partial void OnSearchQueryChanged(string value) => RefreshFrameworks(resetPage: true);

    partial void OnSelectedCategoryChanged(string value)
    {
        UpdateFilterSelection(CategoryFilters, value);
        RefreshFrameworks(resetPage: true);
    }

    private static string[] SplitLanguages(string languages) =>
        languages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    partial void OnSelectedLanguageChanged(string value)
    {
        UpdateFilterSelection(LanguageFilters, value);
        RefreshFrameworks(resetPage: true);
    }

    partial void OnShowFavoritesOnlyChanged(bool value) => RefreshFrameworks(resetPage: true);

    partial void OnSelectedCatalogSortChanged(string value) => RefreshFrameworks(resetPage: true);

    partial void OnIsCatalogGridViewChanged(bool value)
    {
        OnPropertyChanged(nameof(IsCatalogListView));
        OnPropertyChanged(nameof(CatalogColumns));
        OnPropertyChanged(nameof(CatalogCardMinHeight));
    }

    protected override void OnShellPropertyChanged(PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.FavoriteCount))
        {
            OnPropertyChanged(nameof(FavoriteCount));
        }
    }

    private bool CanGoToPreviousCatalogPage() => pageNumber > 1;

    private bool CanGoToNextCatalogPage() => pageNumber < CatalogPageCount;

    private void RefreshCatalogPage()
    {
        PagedFrameworks.Clear();
        foreach (var card in FilteredFrameworks.Skip((pageNumber - 1) * PageSize).Take(PageSize))
        {
            PagedFrameworks.Add(card);
        }

        OnPropertyChanged(nameof(CatalogPageNumber));
        OnPropertyChanged(nameof(CatalogPageStatus));
        OnPropertyChanged(nameof(CatalogPages));
        PreviousCatalogPageCommand.NotifyCanExecuteChanged();
        NextCatalogPageCommand.NotifyCanExecuteChanged();
    }

    private static void UpdateFilterSelection(
        IEnumerable<CatalogFilterOptionViewModel> options,
        string selectedValue)
    {
        foreach (var option in options)
        {
            option.IsSelected = string.Equals(option.Label, selectedValue, StringComparison.Ordinal);
        }
    }
}

public sealed class CatalogFilterOptionViewModel : ObservableObject
{
    private readonly Action select;
    private bool isSelected;

    public CatalogFilterOptionViewModel(string label, Action select, bool isSelected)
    {
        Label = label;
        this.select = select;
        this.isSelected = isSelected;
        SelectCommand = new RelayCommand(this.select);
    }

    public string Label { get; }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }

    public ICommand SelectCommand { get; }
}

public sealed record CatalogPageButtonViewModel(int PageNumber, bool IsCurrent, ICommand Command);
