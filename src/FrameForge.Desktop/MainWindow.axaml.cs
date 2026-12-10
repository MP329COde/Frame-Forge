using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using FrameForge.Desktop.Design;
using FrameForge.Desktop.ViewModels;
using FrameForge.Desktop.Views;
using System.ComponentModel;

namespace FrameForge.Desktop;

public partial class MainWindow : Window
{
    private const double SidebarCollapseWidth = 1100;
    private readonly DispatcherTimer toastTimer;
    private IInputElement? focusBeforePalette;
    private bool waitingForProcessesOnClose;
    private TrayIcon? trayIcon;

    public MainWindow()
    {
        InitializeComponent();
        toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
        toastTimer.Tick += HandleToastTimerTick;
        Closed += (_, _) =>
        {
            trayIcon?.Dispose();
            toastTimer.Stop();
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.ProjectsScreen.Git.Dispose();
            }
        };
        using var iconStream = AssetLoader.Open(
            new Uri("avares://FrameForge.Desktop/Assets/FrameForgeAppIcon.png"));
        Icon = new WindowIcon(iconStream);
        AddHandler(KeyDownEvent, HandleWindowKeyDown, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, HandleGotFocus, RoutingStrategies.Bubble);
        Opened += HandleWindowOpened;
        Closing += HandleWindowClosing;
    }

    private async void HandleWindowClosing(object? sender, WindowClosingEventArgs eventArgs)
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        var scripts = viewModel.ProjectsScreen.Scripts;
        var git = viewModel.ProjectsScreen.Git;
        var gitProbe = git.LoadingTask;
        if (!scripts.IsRunning && gitProbe.IsCompleted)
        {
            return;
        }

        eventArgs.Cancel = true;
        if (waitingForProcessesOnClose)
        {
            return;
        }

        waitingForProcessesOnClose = true;
        git.Dispose();
        if (scripts.StopCommand.CanExecute(null))
        {
            scripts.StopCommand.Execute(null);
        }

        await gitProbe;
        if (scripts.RunCommand.ExecutionTask is { } execution)
        {
            await execution;
        }

        Close();
    }

    public MainWindow(MainWindowViewModel viewModel) : this()
    {
        DataContext = viewModel;
        viewModel.PropertyChanged += HandleViewModelPropertyChanged;
        viewModel.ConfirmationRequested += ConfirmActionAsync;
        viewModel.ToastShown += HandleToastShown;
        viewModel.ClipboardCopyRequested += CopyTextToClipboardAsync;
        viewModel.OutputDirectorySelectionRequested += SelectOutputDirectoryAsync;
        viewModel.ExistingProjectFolderSelectionRequested += SelectExistingProjectFolderAsync;
        viewModel.ConfigurationExportPathSelectionRequested += SelectConfigurationExportPathAsync;
        ApplyTheme(viewModel.SelectedTheme);
        ApplyTextScale(viewModel.TextScaleFactor);
        UpdateTrayIcon(viewModel.SystemTrayEnabled);
        viewModel.ApplyResponsiveSidebarState(Bounds.Width >= SidebarCollapseWidth);
    }

    private void HandleSizeChanged(object? sender, SizeChangedEventArgs eventArgs)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ApplyResponsiveSidebarState(eventArgs.NewSize.Width >= SidebarCollapseWidth);
        }
    }

    private Task<bool> ConfirmActionAsync(ConfirmationRequest request) =>
        new ConfirmationDialog(request).ShowDialog<bool>(this);

    private async Task<string?> SelectOutputDirectoryAsync()
        => await SelectLocalFolderAsync("Choisir le dossier de sortie");

    private async Task<string?> SelectExistingProjectFolderAsync()
        => await SelectLocalFolderAsync("Ajouter un dossier de projet existant");

    private async Task<string?> SelectConfigurationExportPathAsync()
    {
        var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider
            ?? throw new InvalidOperationException("Le sélecteur de stockage n’est pas disponible.");
        var selectedFile = await storageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exporter la configuration FrameForge",
            SuggestedFileName = "frameforge-configuration.json",
            DefaultExtension = "json",
            ShowOverwritePrompt = false,
            FileTypeChoices =
            [
                new FilePickerFileType("Configuration FrameForge (JSON)")
                {
                    Patterns = ["*.json"]
                }
            ]
        });
        return selectedFile?.TryGetLocalPath()
            ?? (selectedFile is null
                ? null
                : throw new InvalidOperationException("Le fichier choisi ne fournit pas de chemin local utilisable."));
    }

    private async Task<string?> SelectLocalFolderAsync(string title)
    {
        var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider
            ?? throw new InvalidOperationException("Le sélecteur de stockage n’est pas disponible.");
        var selectedFolders = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });
        var selectedFolder = selectedFolders.FirstOrDefault();
        if (selectedFolder is null)
        {
            return null;
        }

        return selectedFolder.TryGetLocalPath()
            ?? throw new InvalidOperationException("Le dossier choisi ne fournit pas de chemin local utilisable.");
    }

    private async void HandleWindowOpened(object? sender, EventArgs eventArgs)
    {
        if (DataContext is MainWindowViewModel viewModel
            && viewModel.HomeScreen.CanRefreshToolReadiness)
        {
            await viewModel.HomeScreen.RefreshToolReadinessCommand.ExecuteAsync(null);
        }
    }

    private async Task<ClipboardCopyResult> CopyTextToClipboardAsync(string text)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return ClipboardCopyResult.Failure("Le presse-papiers n’est pas disponible.");
        }

        try
        {
            await clipboard.SetTextAsync(text);
            return ClipboardCopyResult.Success;
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or InvalidOperationException
                or NotSupportedException
                or System.Runtime.InteropServices.COMException)
        {
            return ClipboardCopyResult.Failure(exception.Message);
        }
    }

    private void HandleToastShown(object? sender, EventArgs eventArgs)
    {
        toastTimer.Stop();
        toastTimer.Start();
    }

    private void HandleToastTimerTick(object? sender, EventArgs eventArgs)
    {
        toastTimer.Stop();
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ClearToast();
        }
    }

    private void HandlePaletteOverlayPointerPressed(object? sender, PointerPressedEventArgs eventArgs)
    {
        if (ReferenceEquals(sender, eventArgs.Source)
            && DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ClosePaletteCommand.Execute(null);
        }
    }

    private void HandleWindowKeyDown(object? sender, KeyEventArgs eventArgs)
    {
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        var shortcutModifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (eventArgs.Key == Key.K && eventArgs.KeyModifiers == shortcutModifier)
        {
            if (!viewModel.IsPaletteOpen)
            {
                viewModel.OpenPaletteCommand.Execute(null);
            }

            eventArgs.Handled = true;
        }
        else if (eventArgs.KeyModifiers == shortcutModifier && !viewModel.IsPaletteOpen)
        {
            switch (eventArgs.Key)
            {
                case Key.N when viewModel.HasProjectTemplates:
                    viewModel.NavigateToNewProjectCommand.Execute(null);
                    eventArgs.Handled = true;
                    break;
                case Key.P when viewModel.HasCatalog:
                    viewModel.NavigateToCatalogCommand.Execute(null);
                    eventArgs.Handled = true;
                    break;
                case Key.B:
                    viewModel.ToggleSidebarCommand.Execute(null);
                    eventArgs.Handled = true;
                    break;
                case Key.J:
                    viewModel.NavigateToTerminalCommand.Execute(null);
                    eventArgs.Handled = true;
                    break;
                case Key.OemComma:
                    viewModel.NavigateToSettingsCommand.Execute(null);
                    eventArgs.Handled = true;
                    break;
            }
        }
        else if (viewModel.IsPaletteOpen && eventArgs.Key == Key.Escape)
        {
            viewModel.ClosePaletteCommand.Execute(null);
            eventArgs.Handled = true;
        }
        else if (viewModel.IsPaletteOpen && (eventArgs.Key == Key.Down || eventArgs.Key == Key.Up))
        {
            var count = viewModel.FilteredPaletteEntries.Count;
            if (count > 0)
            {
                var index = viewModel.FilteredPaletteEntries.IndexOf(viewModel.SelectedPaletteEntry!);
                index = Math.Clamp(index + (eventArgs.Key == Key.Down ? 1 : -1), 0, count - 1);
                viewModel.SelectedPaletteEntry = viewModel.FilteredPaletteEntries[index];
                PaletteResults.ScrollIntoView(index);
            }

            eventArgs.Handled = true;
        }
        else if (viewModel.IsPaletteOpen && eventArgs.Key == Key.Enter
            && (FocusManager?.GetFocusedElement() == PaletteSearchBox
                || FocusManager?.GetFocusedElement() is ListBox or ListBoxItem))
        {
            viewModel.ExecutePaletteEntryCommand.Execute(viewModel.SelectedPaletteEntry);
            eventArgs.Handled = true;
        }
    }

    private void HandleGotFocus(object? sender, RoutedEventArgs eventArgs)
    {
        if (DataContext is MainWindowViewModel { IsPaletteOpen: false }
            && eventArgs.Source is IInputElement focused)
        {
            focusBeforePalette = focused;
        }
    }

    private void ApplyTextScale(double factor) =>
        ScaleHost.LayoutTransform = factor == 1.0 ? null : new Avalonia.Media.ScaleTransform(factor, factor);

    private void HandleViewModelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.TextScaleFactor)
            && DataContext is MainWindowViewModel scaleViewModel)
        {
            ApplyTextScale(scaleViewModel.TextScaleFactor);
        }
        else if (eventArgs.PropertyName == nameof(MainWindowViewModel.SystemTrayEnabled)
            && DataContext is MainWindowViewModel trayViewModel)
        {
            UpdateTrayIcon(trayViewModel.SystemTrayEnabled);
        }
        else if (eventArgs.PropertyName == nameof(MainWindowViewModel.SelectedTheme)
            && DataContext is MainWindowViewModel viewModel)
        {
            ApplyTheme(viewModel.SelectedTheme);
        }
        else if (eventArgs.PropertyName == nameof(MainWindowViewModel.CurrentPage))
        {
            Dispatcher.UIThread.Post(() => ContentScrollViewer.Offset = new Vector(0, 0));
        }
        else if (eventArgs.PropertyName == nameof(MainWindowViewModel.IsPaletteOpen)
            && DataContext is MainWindowViewModel paletteViewModel)
        {
            if (paletteViewModel.IsPaletteOpen)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (paletteViewModel.IsPaletteOpen)
                    {
                        PaletteSearchBox.Focus();
                    }
                });
            }
            else
            {
                var previousFocus = focusBeforePalette;
                focusBeforePalette = null;
                Dispatcher.UIThread.Post(() =>
                {
                    if (!paletteViewModel.IsPaletteOpen)
                    {
                        previousFocus?.Focus();
                    }
                });
            }
        }
    }

    private void UpdateTrayIcon(bool enabled)
    {
        if (!enabled)
        {
            trayIcon?.Dispose();
            trayIcon = null;
            return;
        }
        if (trayIcon is not null)
        {
            return;
        }
        var show = new NativeMenuItem("Afficher FrameForge");
        show.Click += (_, _) =>
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        };
        var quit = new NativeMenuItem("Quitter");
        quit.Click += (_, _) => Close();
        var menu = new NativeMenu();
        menu.Items.Add(show);
        menu.Items.Add(quit);
        trayIcon = new TrayIcon
        {
            Icon = Icon,
            ToolTipText = "FrameForge",
            Menu = menu,
            IsVisible = true
        };
        trayIcon.Clicked += (_, _) =>
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        };
    }

    private static void ApplyTheme(string themeName)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        application.RequestedThemeVariant = themeName switch
        {
            "Sombre" => ThemeVariant.Dark,
            "Clair" => ThemeVariant.Light,
            "Contraste élevé" => FrameForgeThemeVariants.HighContrast,
            _ => ThemeVariant.Default
        };
    }
}
