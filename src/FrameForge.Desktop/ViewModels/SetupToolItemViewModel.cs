using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

/// <summary>Une méthode d'installation présentée avec un langage simple : rang, effets sur la machine, droits, durée.</summary>
public sealed class SetupMethodOptionViewModel
{
    public SetupMethodOptionViewModel(ToolInstallPlan plan)
    {
        Plan = plan;
    }

    public ToolInstallPlan Plan { get; }

    public ToolchainMethod Method => Plan.Method;

    public string Label => Method.Label;

    public string Summary => Method.Summary;

    public string RankLabel => Method.Rank switch
    {
        ToolchainMethodRank.Recommended => "Recommandé",
        ToolchainMethodRank.Flexible => "Plus flexible",
        _ => "Manuel"
    };

    public bool IsAutomated => Method.IsAutomated;

    public string ModifiesText => "Modifie : " + string.Join(" ; ", Method.Modifies);

    public string AdminText => Method.Admin switch
    {
        ToolchainAdminLevel.None => "Aucun droit administrateur requis.",
        ToolchainAdminLevel.Prompted => "Le système peut vous demander une autorisation.",
        _ => "Droits administrateur requis : FrameForge ne lance pas cette méthode."
    };

    public string DurationText => $"Durée indicative : environ {Method.EstimatedMinutes} min.";

    public string NetworkText => Plan.NetworkHosts.Count == 0
        ? "Aucun accès réseau."
        : "Accès réseau vers : " + string.Join(", ", Plan.NetworkHosts) + ".";

    public string CommandsText => IsAutomated
        ? string.Join('\n', Plan.Steps.Select(step => $"{step.Number}. {step.CommandLine}"))
        : string.Join('\n', Method.ManualCommands);

    public string CommandsHeading => IsAutomated ? "Commandes exactes exécutées" : "Installation manuelle requise — commande officielle à copier";

    public string UninstallText => "Désinstaller : " + Method.Uninstall;

    public string BlockedText => Plan.BlockedReason ?? string.Empty;

    public bool IsBlocked => Plan.BlockedReason is not null;

    public string AutomationName => $"{RankLabel} : {Label}";

    public override string ToString() => $"{RankLabel} — {Label}";
}

public enum SetupToolDecision
{
    Undecided,
    Queued,
    Skipped
}

public sealed partial class SetupToolItemViewModel : ObservableObject
{
    public SetupToolItemViewModel(ToolSetupStatus status, IReadOnlyList<SetupMethodOptionViewModel> options, ToolLimitation limitation)
    {
        Status = status;
        Options = options;
        Limitation = limitation;
        SelectedOption = options.FirstOrDefault(option => option.IsAutomated && !option.IsBlocked && option.Method.Rank == ToolchainMethodRank.Recommended)
            ?? options.FirstOrDefault(option => option.IsAutomated && !option.IsBlocked)
            ?? options.FirstOrDefault();
        decision = status.Skipped ? SetupToolDecision.Skipped : SetupToolDecision.Undecided;
    }

    public ToolSetupStatus Status { get; }

    public ToolLimitation Limitation { get; }

    public IReadOnlyList<SetupMethodOptionViewModel> Options { get; }

    public ObservableCollection<string> Log { get; } = [];

    [ObservableProperty]
    private SetupMethodOptionViewModel? selectedOption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSkipped), nameof(IsQueued), nameof(DecisionText))]
    private SetupToolDecision decision;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanQueue))]
    private bool networkConsent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanQueue))]
    private bool confirmed;

    [ObservableProperty]
    private string resultText = string.Empty;

    [ObservableProperty]
    private bool? succeeded;

    [ObservableProperty]
    private string profilePreview = string.Empty;

    [ObservableProperty]
    private string profileMessage = string.Empty;

    public string? ProfileTargetPath { get; set; }

    public ToolchainProfileBlock? ProfileLines { get; set; }

    public string? ProfileToolId { get; set; }

    public bool HasResult => ResultText.Length > 0;

    partial void OnResultTextChanged(string value) => OnPropertyChanged(nameof(HasResult));

    public bool HasProfileOffer => ProfilePreview.Length > 0;

    partial void OnProfilePreviewChanged(string value) => OnPropertyChanged(nameof(HasProfileOffer));

    partial void OnSelectedOptionChanged(SetupMethodOptionViewModel? value)
    {
        NetworkConsent = false;
        Confirmed = false;
        OnPropertyChanged(nameof(CanQueue));
        OnPropertyChanged(nameof(HasAutomatedSelection));
    }

    public string Name => Status.Tool.Name;

    public string Purpose => Status.Tool.Purpose;

    public string StateText => Status.State switch
    {
        ToolSetupState.Present => Status.Version is null ? "Présent" : $"Présent — version {Status.Version}",
        ToolSetupState.TooOld => $"Trop ancien — version {Status.Version}",
        _ => "Absent"
    };

    public bool NeedsAttention => Status.NeedsAttention;

    public bool HasOptions => Options.Count > 0;

    public bool HasNoOption => Options.Count == 0;

    public string ManualFallbackText => $"Installation manuelle requise sur ce système : consultez {Status.Tool.OfficialUrl}.";

    public bool IsSkipped => Decision == SetupToolDecision.Skipped;

    public bool IsQueued => Decision == SetupToolDecision.Queued;

    public bool HasAutomatedSelection => SelectedOption is { IsAutomated: true, IsBlocked: false };

    public bool CanQueue => HasAutomatedSelection
        && Confirmed
        && (NetworkConsent || SelectedOption!.Plan.NetworkHosts.Count == 0);

    public string DecisionText => Decision switch
    {
        SetupToolDecision.Queued => "Sera installé avec la méthode choisie",
        SetupToolDecision.Skipped => "Ignoré — vous pourrez le reproposer à tout moment",
        _ => "À décider"
    };

    public string LimitationText => Limitation.Message;

    public string AutomationName => $"{Name} : {StateText}";
}
