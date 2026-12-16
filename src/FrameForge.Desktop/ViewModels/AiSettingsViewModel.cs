using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.ViewModels;

public sealed record AiProviderItemViewModel(AiProviderDefinition Definition)
{
    public string Name => Definition.Name;

    public string PolicyLine => $"{Definition.Policy} Source : {Definition.PolicyUrl} (vérifié le {Definition.VerifiedOn}).";
}

public sealed record AiUnsupportedRouteViewModel(AiUnsupportedRoute Route)
{
    public string Name => Route.Name;

    public string Line => $"{Route.Reason} Source : {Route.SourceUrl} (vérifié le {Route.VerifiedOn}).";
}

public sealed partial class AiSettingsViewModel : ObservableObject
{
    private readonly Lazy<AiService> service;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPolicy), nameof(NeedsKey), nameof(IsRemoteSelection))]
    private AiProviderItemViewModel? selectedProvider;

    [ObservableProperty]
    private string endpoint = "";

    [ObservableProperty]
    private string model = "";

    [ObservableProperty]
    private string apiKey = "";

    [ObservableProperty]
    private bool consent;

    [ObservableProperty]
    private string status = "Aucune IA configurée : FrameForge fonctionne entièrement hors ligne.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfigured))]
    private bool configured;

    [ObservableProperty]
    private bool configuredRemote;

    [ObservableProperty]
    private bool isBusy;

    public AiSettingsViewModel(AiService? aiService = null)
    {
        service = new(() => aiService ?? AiService.CreateDefault());
        var catalog = AiProviderCatalog.LoadEmbedded();
        foreach (var provider in catalog.Providers)
        {
            Providers.Add(new AiProviderItemViewModel(provider));
        }

        foreach (var route in catalog.UnsupportedRoutes)
        {
            UnsupportedRoutes.Add(new AiUnsupportedRouteViewModel(route));
        }

        SelectedProvider = Providers[0];
        Endpoint = SelectedProvider.Definition.DefaultEndpoint ?? "";
        _ = RefreshAsync();
    }

    public ObservableCollection<AiProviderItemViewModel> Providers { get; } = [];

    public ObservableCollection<AiUnsupportedRouteViewModel> UnsupportedRoutes { get; } = [];

    public string SelectedPolicy => SelectedProvider?.PolicyLine ?? "";

    public bool NeedsKey => SelectedProvider?.Definition.RequiresKey == true;

    public bool IsRemoteSelection => SelectedProvider?.Definition.Connection != AiConnectionKind.Local;

    public bool IsConfigured => Configured;

    public AiService Service => service.Value;

    partial void OnSelectedProviderChanged(AiProviderItemViewModel? value)
    {
        Endpoint = value?.Definition.DefaultEndpoint ?? "";
        Consent = false;
    }

    public async Task RefreshAsync()
    {
        try
        {
            var state = await service.Value.StatusAsync(includeKey: false);
            if (state is not null)
            {
                // Selecting the provider resets the endpoint, so the saved values are applied after it.
                SelectedProvider = Providers.FirstOrDefault(item => item.Definition.Id == state.ProviderId) ?? SelectedProvider;
                Endpoint = state.Endpoint;
                Model = state.Model;
                Consent = state.Consented;
            }

            Configured = state is not null;
            ConfiguredRemote = state?.Remote == true;
            Status = state is null
                ? "Aucune IA configurée : FrameForge fonctionne entièrement hors ligne."
                : state.Remote
                    ? $"{state.ProviderName} configuré (modèle {state.Model}). Service distant : consentement {(state.Consented ? "accordé" : "absent")}."
                    : $"{state.ProviderName} configuré (modèle {state.Model}). Service local : rien ne quitte votre machine.";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or PlatformNotSupportedException
            or System.Text.Json.JsonException or ArgumentException)
        {
            Configured = false;
            Status = "Configuration d'IA illisible ou trousseau indisponible.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ConnectAsync()
    {
        if (SelectedProvider is null)
        {
            return;
        }

        var key = ApiKey;
        ApiKey = "";
        await RunAsync("Enregistrement…", async () =>
        {
            await service.Value.ConnectAsync(SelectedProvider.Definition.Id, Endpoint, Model, key, Consent);
            await RefreshAsync();
            Status += " Utilisez « Tester » pour vérifier la connexion.";
        });
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task TestAsync()
    {
        await RunAsync("Test en cours…", async () =>
        {
            var answer = await service.Value.TestAsync();
            Status = $"Connexion réussie. Réponse du modèle : {(answer.Length > 80 ? answer[..80] : answer)}";
        });
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task DisconnectAsync()
    {
        await RunAsync("Déconnexion…", async () =>
        {
            await service.Value.DisconnectAsync();
            ApiKey = "";
            Model = "";
            await RefreshAsync();
        });
    }

    private bool CanRun() => !IsBusy;

    partial void OnIsBusyChanged(bool value)
    {
        ConnectCommand.NotifyCanExecuteChanged();
        TestCommand.NotifyCanExecuteChanged();
        DisconnectCommand.NotifyCanExecuteChanged();
    }

    private async Task RunAsync(string progress, Func<Task> action)
    {
        IsBusy = true;
        Status = progress;
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is AiResponseException or ArgumentException or InvalidOperationException
            or InvalidDataException or IOException or PlatformNotSupportedException)
        {
            // Messages come from FrameForge itself and never contain the key.
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
