using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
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
        Opened += (_, _) => ScheduleNavIndicatorUpdate();
        SidebarScroll.ScrollChanged += (_, _) => ScheduleNavIndicatorUpdate();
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
        ApplyPersonalization(viewModel);
        ApplyTextScale(viewModel.TextScaleFactor);
        UpdateTrayIcon(viewModel.SystemTrayEnabled);
        viewModel.ApplyResponsiveSidebarState(Bounds.Width >= SidebarCollapseWidth);
    }

    private bool navIndicatorUpdateScheduled;

    private void ScheduleNavIndicatorUpdate()
    {
        if (navIndicatorUpdateScheduled)
        {
            return;
        }

        navIndicatorUpdateScheduled = true;
        Dispatcher.UIThread.Post(() =>
        {
            navIndicatorUpdateScheduled = false;
            UpdateNavIndicator();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// Place le fond de sélection de la barre latérale derrière le bouton de navigation actif. Les transitions de
    /// <c>Canvas.Top</c> et de <c>Height</c> (FrameForgeMotion.axaml) le font glisser d'une entrée à l'autre ;
    /// quand les animations sont réduites il saute directement à sa place.
    /// </summary>
    private void UpdateNavIndicator()
    {
        var current = SidebarHost.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(button => button.Classes.Contains("nav-current") && button.IsEffectivelyVisible);
        if (current is null || current.TranslatePoint(new Point(0, 0), SidebarHost) is not { } origin
            || current.Bounds.Height <= 0)
        {
            NavIndicator.Opacity = 0;
            return;
        }

        // Une entrée qui a défilé hors de la zone ne doit pas peindre par-dessus le pied de la barre.
        var scrolls = current.GetVisualAncestors().Contains(SidebarScroll);
        var limit = scrolls ? SidebarScroll.Bounds.Height : SidebarHost.Bounds.Height;
        var top = Math.Max(0, origin.Y);
        var bottom = Math.Min(limit, origin.Y + current.Bounds.Height);
        if (bottom <= top)
        {
            NavIndicator.Opacity = 0;
            return;
        }

        // Le premier placement ne doit pas glisser depuis le haut : on le fait sans transition.
        var firstPlacement = NavIndicator.Opacity == 0;
        var transitions = NavIndicator.Transitions;
        if (firstPlacement)
        {
            NavIndicator.Transitions = null;
        }

        Canvas.SetLeft(NavIndicator, origin.X);
        Canvas.SetTop(NavIndicator, top);
        NavIndicator.Width = current.Bounds.Width;
        NavIndicator.Height = bottom - top;
        NavIndicator.Opacity = 1;
        if (firstPlacement)
        {
            NavIndicator.Transitions = transitions;
        }
    }

    private void HandleSizeChanged(object? sender, SizeChangedEventArgs eventArgs)
    {
        ScheduleNavIndicatorUpdate();
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ApplyResponsiveSidebarState(eventArgs.NewSize.Width >= SidebarCollapseWidth);
        }
    }

    private Task<bool> ConfirmActionAsync(ConfirmationRequest request)
    {
        var dialog = new ConfirmationDialog(request);
        dialog.Classes.Set(Motion.ReduceMotionClass, Classes.Contains(Motion.ReduceMotionClass));
        return dialog.ShowDialog<bool>(this);
    }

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

    private static void ApplyPersonalization(MainWindowViewModel viewModel)
    {
        if (Application.Current?.Resources.MergedDictionaries.OfType<TokenResources>().FirstOrDefault() is { } tokens)
        {
            tokens.ApplyAccent(viewModel.AccentColor);
            tokens.ApplyCorners(viewModel.CornerStyle);
        }
    }

    /// <summary>Après un changement d'écran, ses blocs apparaissent l'un après l'autre.</summary>
    private void CascadeCurrentScreen()
    {
        if (DataContext is not MainWindowViewModel { IsExpressiveMotion: true })
        {
            return;
        }

        var screen = this.GetVisualDescendants().OfType<UserControl>()
            .FirstOrDefault(view => view.Classes.Contains("screen") && view.IsEffectivelyVisible);
        if (screen is not null)
        {
            Motion.Cascade(screen);
        }
    }

    private void HandleViewModelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainWindowViewModel.CurrentPage))
        {
            Dispatcher.UIThread.Post(CascadeCurrentScreen, DispatcherPriority.Loaded);
        }

        if (eventArgs.PropertyName is nameof(MainWindowViewModel.AccentColor) or nameof(MainWindowViewModel.CornerStyle)
            && DataContext is MainWindowViewModel personalized)
        {
            ApplyPersonalization(personalized);
        }
        else if (eventArgs.PropertyName == nameof(MainWindowViewModel.SidebarColumn))
        {
            ScheduleNavIndicatorUpdate();
        }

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
        else if (eventArgs.PropertyName is { } name
            && (name.EndsWith("Page", StringComparison.Ordinal)
                || name.EndsWith("NavigationActive", StringComparison.Ordinal)
                || name.EndsWith("Entry", StringComparison.Ordinal)
                || name is nameof(MainWindowViewModel.IsSidebarExpanded) or nameof(MainWindowViewModel.HasCatalog)))
        {
            ScheduleNavIndicatorUpdate();
            if (name == nameof(MainWindowViewModel.CurrentPage))
            {
                Dispatcher.UIThread.Post(() => ContentScrollViewer.Offset = new Vector(0, 0));
            }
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
