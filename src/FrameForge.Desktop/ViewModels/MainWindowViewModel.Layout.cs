using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FrameForge.Desktop.ViewModels;

/// <summary>Élément facultatif de l'interface que l'utilisateur peut afficher ou masquer.</summary>
public sealed partial class LayoutOptionViewModel(string key, string label, Action<LayoutOptionViewModel> changed)
    : ObservableObject
{
    [ObservableProperty]
    private bool isShown = true;

    public string Key { get; } = key;

    public string Label { get; } = label;

    partial void OnIsShownChanged(bool value) => changed(this);
}

public partial class MainWindowViewModel
{
    private const string ServicesEntryKey = "nav.services";
    private const string DependenciesEntryKey = "nav.dependencies";
    private const string TerminalEntryKey = "nav.terminal";
    private const string ActivityEntryKey = "nav.activity";
    private const string HomeSetupKey = "home.setup";
    private const string HomeDescribeKey = "home.describe";
    private const string HomeResumeKey = "home.resume";
    private const string HomeMachineKey = "home.machine";

    // Les clés inconnues (version plus récente) sont conservées telles quelles à l'enregistrement.
    private readonly HashSet<string> hiddenLayoutItems = new(StringComparer.Ordinal);
    private IReadOnlyList<LayoutOptionViewModel>? sidebarLayoutOptions;
    private IReadOnlyList<LayoutOptionViewModel>? homeLayoutOptions;

    public IReadOnlyList<LayoutOptionViewModel> SidebarLayoutOptions => sidebarLayoutOptions ??=
    [
        CreateLayoutOption(ServicesEntryKey, "Services"),
        CreateLayoutOption(DependenciesEntryKey, "Dépendances"),
        CreateLayoutOption(TerminalEntryKey, "Terminal"),
        CreateLayoutOption(ActivityEntryKey, "Activité")
    ];

    public IReadOnlyList<LayoutOptionViewModel> HomeLayoutOptions => homeLayoutOptions ??=
    [
        CreateLayoutOption(HomeSetupKey, "Rappel « Préparer mon poste »"),
        CreateLayoutOption(HomeDescribeKey, "Décrire un projet"),
        CreateLayoutOption(HomeResumeKey, "Reprendre"),
        CreateLayoutOption(HomeMachineKey, "État du poste")
    ];

    public bool ShowServicesEntry => IsLayoutItemShown(ServicesEntryKey);

    public bool ShowDependenciesEntry => IsLayoutItemShown(DependenciesEntryKey);

    public bool ShowTerminalEntry => IsLayoutItemShown(TerminalEntryKey);

    public bool ShowActivityEntry => IsLayoutItemShown(ActivityEntryKey);

    public bool ShowHomeSetup => IsLayoutItemShown(HomeSetupKey);

    public bool ShowHomeDescribe => IsLayoutItemShown(HomeDescribeKey);

    public bool ShowHomeResume => IsLayoutItemShown(HomeResumeKey);

    public bool ShowHomeMachine => IsLayoutItemShown(HomeMachineKey);

    public bool ShowHomeResumeRow => ShowHomeResume || ShowHomeMachine;

    [RelayCommand]
    private void ResetLayout()
    {
        foreach (var option in SidebarLayoutOptions.Concat(HomeLayoutOptions))
        {
            option.IsShown = true;
        }

        SidebarPosition = SidebarPositionChoices[0];
    }

    private bool IsLayoutItemShown(string key) => !hiddenLayoutItems.Contains(key);

    private LayoutOptionViewModel CreateLayoutOption(string key, string label) =>
        new(key, label, HandleLayoutOptionChanged) { IsShown = IsLayoutItemShown(key) };

    private void ApplyHiddenLayoutItems(IReadOnlyList<string> keys)
    {
        hiddenLayoutItems.UnionWith(keys);
        foreach (var option in SidebarLayoutOptions.Concat(HomeLayoutOptions))
        {
            option.IsShown = IsLayoutItemShown(option.Key);
        }
    }

    private void HandleLayoutOptionChanged(LayoutOptionViewModel option)
    {
        var changed = option.IsShown ? hiddenLayoutItems.Remove(option.Key) : hiddenLayoutItems.Add(option.Key);
        if (!changed)
        {
            return;
        }

        OnPropertyChanged(nameof(ShowServicesEntry));
        OnPropertyChanged(nameof(ShowDependenciesEntry));
        OnPropertyChanged(nameof(ShowTerminalEntry));
        OnPropertyChanged(nameof(ShowActivityEntry));
        OnPropertyChanged(nameof(ShowHomeSetup));
        OnPropertyChanged(nameof(ShowHomeDescribe));
        OnPropertyChanged(nameof(ShowHomeResume));
        OnPropertyChanged(nameof(ShowHomeMachine));
        OnPropertyChanged(nameof(ShowHomeResumeRow));
        OnPropertyChanged(nameof(NavigationEntryCount));
        if (!isApplyingPreferences)
        {
            _ = SavePreferencesAsync();
        }
    }
}
