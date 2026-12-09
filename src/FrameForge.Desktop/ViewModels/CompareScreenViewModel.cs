using FrameForge.Core;
using CommunityToolkit.Mvvm.Input;

namespace FrameForge.Desktop.ViewModels;

public sealed partial class CompareScreenViewModel : ScreenViewModel
{
    private readonly FrameworkCatalog? catalog;
    private readonly List<string> comparedFrameworkIds = [];

    public CompareScreenViewModel(MainWindowViewModel shell, FrameworkCatalog? catalog)
        : base(shell)
    {
        this.catalog = catalog;
    }

    public override bool IsActive => Shell.IsComparePage;

    public int CompareCount => comparedFrameworkIds.Count;

    public int CompareColumnCount => Math.Max(1, CompareCount);

    public bool HasNoComparisons => comparedFrameworkIds.Count == 0;

    public IReadOnlyList<FrameworkCardViewModel> ComparedFrameworks => catalog is null
        ? Array.Empty<FrameworkCardViewModel>()
        : comparedFrameworkIds
            .Select(catalog.FindById)
            .OfType<FrameworkDefinition>()
            .Select(Shell.CreateFrameworkCard)
            .ToArray();

    [RelayCommand]
    private void ToggleComparison(FrameworkCardViewModel? framework)
    {
        if (framework is null)
        {
            return;
        }

        var id = framework.Framework.Id;
        if (!comparedFrameworkIds.Remove(id))
        {
            if (comparedFrameworkIds.Count >= 3)
            {
                Shell.StatusText = "Vous pouvez comparer jusqu’à trois frameworks.";
                return;
            }

            comparedFrameworkIds.Add(id);
        }

        OnPropertyChanged(nameof(ComparedFrameworks));
        OnPropertyChanged(nameof(CompareCount));
        OnPropertyChanged(nameof(CompareColumnCount));
        OnPropertyChanged(nameof(HasNoComparisons));
        Shell.StatusText = $"{CompareCount} framework(s) sélectionné(s) pour la comparaison.";
    }
}
