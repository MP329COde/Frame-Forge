using System.Text.Json;
using FrameForge.Core;
using FrameForge.Desktop.Services;
using FrameForge.Desktop.ViewModels;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Tests;

public sealed class SettingsScreenViewModelTests
{
    [Fact]
    public void DependencyPoliciesAreVisibleAndNavigateWithoutEnablingNetwork()
    {
        var viewModel = CreateViewModel();
        var settings = viewModel.SettingsScreen;
        settings.InstanceUrl = "https://example.invalid";
        Assert.Contains("consentement explicite", settings.DependencyNetworkPolicy, StringComparison.Ordinal);
        Assert.Contains("sans changement majeur", settings.DependencyUpdatePolicy, StringComparison.Ordinal);
        Assert.Contains("sans mise à jour du verrou", settings.DependencyWritePolicy, StringComparison.Ordinal);
        Assert.False(viewModel.DependenciesScreen.NetworkConsentGranted);

        settings.OpenDependenciesCommand.Execute(null);

        Assert.True(viewModel.IsDependenciesPage);
        Assert.False(viewModel.DependenciesScreen.NetworkConsentGranted);
        Assert.Equal("https://example.invalid", settings.InstanceUrl);
    }

    [Fact]
    public async Task EditorTerminalAndTrayPreferencesAreRestoredAndPreservedByCliConfiguration()
    {
        var directory = CreateTestDirectory();
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            var viewModel = CreateViewModel(store);
            var editor = new ProjectEditor("vscode", "Visual Studio Code");
            viewModel.ProjectsScreen.AvailableEditors.Add(editor);
            viewModel.ProjectsScreen.SelectedEditor = editor;
            var terminal = new ProjectTerminal("terminal-test", "Terminal de test");
            viewModel.ProjectsScreen.AvailableTerminals.Add(terminal);
            viewModel.SettingsScreen.SelectedTerminal = terminal;
            viewModel.SystemTrayEnabled = true;
            await viewModel.SelectThemeCommand.ExecuteAsync("Clair");
            var preferences = await store.LoadAsync();
            Assert.Equal("vscode", preferences.EditorId);
            Assert.Equal("terminal-test", preferences.TerminalId);
            Assert.True(preferences.SystemTrayEnabled);
            var changed = LocalConfigurationService.SetTheme(preferences, "Sombre");
            Assert.Equal("vscode", changed.EditorId);
            Assert.Equal("terminal-test", changed.TerminalId);
            Assert.True(changed.SystemTrayEnabled);
            var restored = CreateViewModel(store, changed);
            restored.ProjectsScreen.AvailableEditors.Add(editor);
            restored.ProjectsScreen.AvailableTerminals.Add(terminal);
            Assert.Equal("vscode", restored.ProjectsScreen.SelectedEditor?.Id);
            Assert.Equal("terminal-test", restored.SettingsScreen.SelectedTerminal?.Id);
            Assert.True(restored.SystemTrayEnabled);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SessionStartupIsExplicitlyToggledAndFailuresAreReported()
    {
        var startup = new FakeStartup();
        var viewModel = new MainWindowViewModel(null, null, new StubProjectGenerationService(), sessionStartup: startup);
        Assert.False(startup.Enabled);
        viewModel.SettingsScreen.ToggleSessionStartupCommand.Execute(null);
        Assert.True(startup.Enabled);
        Assert.True(viewModel.SettingsScreen.SessionStartupEnabled);
        startup.Fail = true;
        viewModel.SettingsScreen.ToggleSessionStartupCommand.Execute(null);
        Assert.True(startup.Enabled);
        Assert.Contains("inchangé", viewModel.SettingsScreen.SessionStartupStatus);
    }

    private sealed class FakeStartup : ISessionStartup
    {
        public bool IsSupported => true;
        public bool Enabled { get; private set; }
        public bool Fail { get; set; }
        public bool IsEnabled() => Enabled;
        public void SetEnabled(bool enabled)
        {
            if (Fail)
            {
                throw new IOException("refus");
            }
            Enabled = enabled;
        }
    }

    [Fact]
    public async Task SettingsPersistAndRestoreAppliedPreferences()
    {
        var directory = CreateTestDirectory();
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            var viewModel = CreateViewModel(store);
            viewModel.Density = "Compacte";
            viewModel.SidebarCollapsed = true;
            viewModel.StartPage = "Projets";
            viewModel.NotificationsEnabled = false;
            await viewModel.SelectThemeCommand.ExecuteAsync("Clair");

            var restored = CreateViewModel(store, await store.LoadAsync());

            Assert.Equal("Clair", restored.SelectedTheme);
            Assert.Equal("Compacte", restored.Density);
            Assert.True(restored.IsCompactDensity);
            Assert.True(restored.SidebarCollapsed);
            Assert.False(restored.IsSidebarExpanded);
            restored.ApplyResponsiveSidebarState(isExpanded: true);
            Assert.False(restored.IsSidebarExpanded);
            Assert.Equal("Projets", restored.StartPage);
            Assert.Equal("Projets", restored.CurrentPage);
            Assert.False(restored.NotificationsEnabled);
            restored.ShowToast("masqué");
            Assert.False(restored.HasToast);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task AccessibilityPreferencesPersistAndRestore()
    {
        var directory = CreateTestDirectory();
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            var viewModel = CreateViewModel(store);
            Assert.Equal(1.0, viewModel.TextScaleFactor);
            viewModel.TextScale = "130 %";
            viewModel.ReduceMotion = true;
            Assert.Equal(1.3, viewModel.TextScaleFactor);
            await viewModel.SelectThemeCommand.ExecuteAsync("Contraste élevé");

            var restored = CreateViewModel(store, await store.LoadAsync());

            Assert.Equal("130 %", restored.TextScale);
            Assert.Equal(1.3, restored.TextScaleFactor);
            Assert.True(restored.ReduceMotion);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SettingsAreAvailableFromNavigationAndCommandPalette()
    {
        var viewModel = CreateViewModel();

        viewModel.NavigateToSettingsCommand.Execute(null);

        Assert.True(viewModel.IsSettingsPage);
        Assert.True(viewModel.SettingsScreen.IsActive);
        Assert.Equal("SYSTÈME", viewModel.CurrentPageSection);

        viewModel.NavigateBackCommand.Execute(null);
        viewModel.OpenPaletteCommand.Execute(null);
        viewModel.PaletteQuery = "paramètres";

        Assert.Equal("Ouvrir : Paramètres",
            Assert.Single(viewModel.FilteredPaletteEntries).Label);
        Assert.Equal(6, viewModel.SystemNavigationCount);
    }

    [Fact]
    public void ShortcutListContainsOnlyShortcutsRegisteredForAvailableFeatures()
    {
        var viewModel = CreateViewModel();
        var shortcuts = viewModel.SettingsScreen.Shortcuts;

        Assert.Contains(shortcuts, shortcut => shortcut.Action == "Ouvrir la palette de commandes");
        Assert.Contains(shortcuts, shortcut => shortcut.Action == "Afficher ou réduire la navigation");
        Assert.Contains(shortcuts, shortcut => shortcut.Action == "Ouvrir le terminal");
        Assert.Contains(shortcuts, shortcut => shortcut.Action == "Ouvrir les paramètres");
        Assert.DoesNotContain(shortcuts, shortcut => shortcut.Action == "Créer un nouveau projet");
        Assert.DoesNotContain(shortcuts, shortcut => shortcut.Action == "Ouvrir le catalogue");
        var modifier = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";
        Assert.Equal($"{modifier},",
            Assert.Single(shortcuts, shortcut => shortcut.Action == "Ouvrir les paramètres").Shortcut);
    }

    [Fact]
    public async Task ConfigurationExportExcludesHistoryAndNeverOverwrites()
    {
        var directory = CreateTestDirectory();
        try
        {
            var historyEntry = new RecentProject(
                "Projet privé",
                "asp-net-core",
                Path.Combine(directory, "dossier-prive"),
                DateTimeOffset.UtcNow);
            var preferences = new LocalPreferences(
                "Clair",
                ["react"],
                [historyEntry],
                "Compacte",
                sidebarCollapsed: true,
                startPage: "Projets",
                notificationsEnabled: false);
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            await store.SaveAsync(preferences);
            var exportPath = Path.Combine(directory, "configuration.json");
            var viewModel = CreateViewModel(store, preferences);
            viewModel.ConfigurationExportPathSelectionRequested += () => Task.FromResult<string?>(exportPath);

            await viewModel.SettingsScreen.ExportConfigurationCommand.ExecuteAsync(null);

            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(exportPath));
            var root = json.RootElement;
            Assert.Equal("Clair", root.GetProperty("theme").GetString());
            Assert.Equal("Compacte", root.GetProperty("density").GetString());
            Assert.Equal("Projets", root.GetProperty("startPage").GetString());
            Assert.False(root.GetProperty("notificationsEnabled").GetBoolean());
            Assert.False(root.TryGetProperty("recentProjects", out _));
            Assert.False(root.TryGetProperty("projectPath", out _));
            Assert.False(root.TryGetProperty("secret", out _));
            Assert.Equal("Configuration exportée. L’historique des projets et les secrets sont exclus.",
                viewModel.SettingsScreen.ExportStatus);

            await File.WriteAllTextAsync(exportPath, "à conserver");
            await Assert.ThrowsAsync<IOException>(() =>
                store.ExportConfigurationAsync(exportPath, preferences));
            Assert.Equal("à conserver", await File.ReadAllTextAsync(exportPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ConfigurationExportRejectsLinkedDirectoriesAndCancellationDoesNotLeaveAFile()
    {
        var directory = CreateTestDirectory();
        try
        {
            var store = new LocalPreferencesStore(Path.Combine(directory, "preferences.json"));
            var preferences = new LocalPreferences("Sombre", []);
            var realDirectory = Path.Combine(directory, "real");
            Directory.CreateDirectory(realDirectory);
            var linkedDirectory = Path.Combine(directory, "link");
            Directory.CreateSymbolicLink(linkedDirectory, realDirectory);

            await Assert.ThrowsAsync<IOException>(() => store.ExportConfigurationAsync(
                Path.Combine(linkedDirectory, "configuration.json"), preferences));
            Assert.Empty(Directory.EnumerateFiles(realDirectory));
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var cancelledPath = Path.Combine(directory, "cancelled.json");
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.ExportConfigurationAsync(cancelledPath, preferences, cancelled.Token));
            Assert.False(File.Exists(cancelledPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SettingsJournalActionUsesTheExistingDestructiveConfirmation()
    {
        var directory = CreateTestDirectory();
        try
        {
            var store = new LocalActivityStore(Path.Combine(directory, "activity.db"));
            await store.RecordAsync(new ActivityEvent(
                Guid.NewGuid(), ActivityEventKind.Completed, DateTimeOffset.UtcNow));
            var viewModel = CreateViewModel(activityStore: store);
            ConfirmationRequest? requestedConfirmation = null;
            viewModel.ConfirmationRequested += request =>
            {
                requestedConfirmation = request;
                return Task.FromResult(false);
            };

            await viewModel.SettingsScreen.ClearActivityJournalCommand.ExecuteAsync(null);

            Assert.Equal("Effacer le journal d’activité", requestedConfirmation?.Title);
            Assert.Equal("Effacement annulé ; journal conservé.", viewModel.SettingsScreen.JournalActionStatus);
            Assert.Equal(1, (await store.LoadPageAsync(ActivityFilter.All, 0, 20)).TotalEventCount);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static MainWindowViewModel CreateViewModel(
        LocalPreferencesStore? preferencesStore = null,
        LocalPreferences? preferences = null,
        IActivityStore? activityStore = null) =>
        new(
            null,
            null,
            new StubProjectGenerationService(),
            preferencesStore,
            preferences,
            activityStore: activityStore);

    private static string CreateTestDirectory()
    {
        var directory = Path.Combine(
            Directory.GetCurrentDirectory(),
            $"frameforge-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class StubProjectGenerationService : IProjectGenerationService
    {
        public Task<ProjectGenerationResult> GenerateAsync(
            ProjectGenerationPlan plan,
            bool allowNetwork,
            CancellationToken cancellationToken,
            IProgress<ProjectGenerationOutput>? progress = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new ProjectGenerationResult(plan.TargetPath, "terminé", string.Empty));
        }
    }
}
