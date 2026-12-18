using System.ComponentModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Floaty.Models;
using Floaty.Services;
using Floaty.ViewModels;
using Floaty.Views;
using Microsoft.Win32;

namespace Floaty;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly MainViewModel _viewModel;
    private readonly GitHubReleaseService _gitHubReleaseService = new();
    private readonly DispatcherTimer _settingsSaveTimer;
    private Point _captureStart;
    private bool _isCapturing;
    private bool _hasStartedUpdateCheck;
    private TouchDevice? _captureTouchDevice;
    private TouchDevice? _toolbarTouchDevice;
    private Point _toolbarTouchLastPoint;

    public MainWindow(AppSettings settings, SettingsService settingsService)
    {
        InitializeComponent();
        ApplyResizeBorder(settings.TouchResizeBorder);
        AddHandler(ViewerCaptureEvents.CaptureRequestedEvent, new RoutedEventHandler(Viewer_CaptureRequested));
        WireTabContextMenuHandlers();
        _settingsService = settingsService;
        _viewModel = new MainViewModel(settings);
        _viewModel.Tabs.CollectionChanged += Tabs_CollectionChanged;
        _settingsSaveTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        _settingsSaveTimer.Tick += (_, _) => PersistRecentSettings();
        _settingsSaveTimer.Start();
        TabsList.ItemContainerGenerator.StatusChanged += (_, _) => UpdateTabLayout();
        SizeChanged += (_, _) =>
        {
            UpdateTabLayout();
            ScheduleFloatingToolbarPositionUpdate();
        };
        DataContext = _viewModel;
        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.DarkMode))
                ((App)Application.Current).ApplyTheme(_viewModel.DarkMode);
            else if (e.PropertyName == nameof(MainViewModel.CompactMode))
                ApplyCompactMode(_viewModel.CompactMode);
            else if (e.PropertyName == nameof(MainViewModel.SelectedTab))
                ScheduleFloatingToolbarPositionUpdate();
        };
        _viewModel.ErrorOccurred += message => Dispatcher.BeginInvoke(() =>
            MessageBox.Show(this, message, "Floaty", MessageBoxButton.OK, MessageBoxImage.Warning));

        Width = settings.WindowWidth;
        Height = settings.WindowHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ApplyCompactMode(settings.CompactMode);
        SetCornerMoveHandlesVisibility(settings.ShowCornerMoveHandles);
        if (settings.WindowLeft is { } savedLeft
            && settings.WindowTop is { } savedTop
            && double.IsFinite(savedLeft)
            && double.IsFinite(savedTop))
        {
            Left = Math.Clamp(savedLeft, SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width);
            Top = Math.Clamp(savedTop, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height);
            WindowStartupLocation = WindowStartupLocation.Manual;
        }

        Closing += Window_Closing;
        Loaded += MainWindow_Loaded;
    }

    private void WireTabContextMenuHandlers()
    {
        var style = (Style)FindResource("TabListItemStyle");
        var contextMenuSetter = style.Setters
            .OfType<Setter>()
            .Single(setter => setter.Property == FrameworkElement.ContextMenuProperty);
        var contextMenu = (ContextMenu)contextMenuSetter.Value;
        foreach (var menuItem in contextMenu.Items.OfType<MenuItem>())
        {
            switch (menuItem.Tag as string)
            {
                case "Close":
                    menuItem.Click += CloseContextTab_Click;
                    break;
                case "CloseOthers":
                    menuItem.Click += CloseOtherContextTabs_Click;
                    break;
                case "Reveal":
                    menuItem.Click += RevealContextTab_Click;
                    break;
                case "CopyPath":
                    menuItem.Click += CopyContextTabPath_Click;
                    break;
                default:
                    throw new InvalidOperationException("Unbekannte Aktion im Tab-Kontextmenü.");
            }
        }
    }

    public void OpenFiles(IEnumerable<string> paths)
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Show();
        Activate();
        _ = OpenFilesSafelyAsync(paths.ToArray());
    }

    private async Task OpenFilesSafelyAsync(IReadOnlyList<string> paths)
    {
        try
        {
            await _viewModel.OpenFilesAsync(paths);
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_OpenFiles"), exception);
        }
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateTabLayout();
        ScheduleFloatingToolbarPositionUpdate();
        if (_viewModel.Settings.ReopenLastFiles && _viewModel.Settings.LastFiles.Count > 0)
            OpenFiles(_viewModel.Settings.LastFiles);

        if (!_hasStartedUpdateCheck)
        {
            _hasStartedUpdateCheck = true;
            _ = CheckForUpdatesAsync();
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (!_viewModel.Settings.CheckForUpdates)
            return;

        GitHubRelease? release;
        try
        {
            release = await _gitHubReleaseService.GetLatestReleaseAsync();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException or IOException or System.Text.Json.JsonException)
        {
            Trace.TraceWarning("GitHub update check failed: {0}", exception);
            return;
        }

        if (release is null)
            return;

        if (!_viewModel.Settings.CheckForUpdates
            || !IsLoaded
            || !IsVisible
            || string.Equals(
                _viewModel.Settings.SkippedUpdateTag,
                release.TagName,
                StringComparison.OrdinalIgnoreCase)
            || _viewModel.Settings.UpdateSnoozedOn?.Date == DateTime.Today)
        {
            return;
        }

        var installedVersion = typeof(MainWindow).Assembly.GetName().Version;
        if (installedVersion is null
            || !GitHubReleaseService.IsNewerRelease(installedVersion, release.TagName))
        {
            return;
        }

        var dialog = new UpdateAvailableWindow(
            installedVersion.ToString(3),
            release.TagName)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true)
            return;

        switch (dialog.Action)
        {
            case UpdatePromptAction.Download:
                OpenUpdateReleasePage(release.ReleasePage);
                break;
            case UpdatePromptAction.LaterToday:
                _viewModel.Settings.UpdateSnoozedOn = DateTime.Today;
                PersistRecentSettings();
                break;
            case UpdatePromptAction.SkipVersion:
                _viewModel.Settings.SkippedUpdateTag = release.TagName;
                _viewModel.Settings.UpdateSnoozedOn = null;
                PersistRecentSettings();
                break;
        }
    }

    private void OpenUpdateReleasePage(Uri releasePage)
    {
        try
        {
            Process.Start(new ProcessStartInfo(releasePage.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            ShowActionError(LocalizationService.GetString("Error_OpenUpdatePage"), exception);
        }
    }

    private void Toolbar_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed
            || IsInteractiveToolbarElement(e.OriginalSource as DependencyObject, sender as DependencyObject))
            return;

        e.Handled = true;
        DragMove();
    }

    private void Toolbar_PreviewTouchDown(object sender, TouchEventArgs e)
    {
        var position = e.GetTouchPoint(this).Position;
        if (sender is not Border toolbar
            || _toolbarTouchDevice is not null
            || IsInteractiveToolbarElement(e.OriginalSource as DependencyObject, toolbar)
            || !e.TouchDevice.Capture(toolbar))
        {
            return;
        }

        _toolbarTouchDevice = e.TouchDevice;
        _toolbarTouchLastPoint = position;
        e.Handled = true;
    }

    private void Toolbar_PreviewTouchMove(object sender, TouchEventArgs e)
    {
        if (_toolbarTouchDevice != e.TouchDevice)
            return;

        var current = e.GetTouchPoint(this).Position;
        var delta = current - _toolbarTouchLastPoint;
        Left += delta.X;
        Top += delta.Y;
        _toolbarTouchLastPoint = current;
        e.Handled = true;
    }

    private void Toolbar_PreviewTouchUp(object sender, TouchEventArgs e)
    {
        if (_toolbarTouchDevice != e.TouchDevice)
            return;

        e.TouchDevice.Capture(null);
        _toolbarTouchDevice = null;
        e.Handled = true;
    }

    private static bool IsInteractiveToolbarElement(DependencyObject? source, DependencyObject? toolbar)
    {
        while (source is not null && source != toolbar)
        {
            if (source is ButtonBase or MenuItem or ListBoxItem)
                return true;

            source = source switch
            {
                FrameworkContentElement contentElement => contentElement.Parent,
                Visual or Visual3D => VisualTreeHelper.GetParent(source),
                _ => LogicalTreeHelper.GetParent(source)
            };
        }

        return false;
    }

    private void Tabs_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(UpdateTabLayout);
        if (e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Reset)
            Dispatcher.BeginInvoke(new Action(PersistRecentSettings), DispatcherPriority.Background);
    }

    private void TabsDropdownButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var tab in _viewModel.Tabs)
        {
            var item = new MenuItem
            {
                Header = tab.Title,
                IsCheckable = true,
                IsChecked = ReferenceEquals(_viewModel.SelectedTab, tab),
                Tag = tab,
                ToolTip = tab.Path
            };
            item.Click += TabDropdownItem_Click;
            menu.Items.Add(item);
        }

        menu.PlacementTarget = sender as UIElement ?? TabsDropdownButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void CompactMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu })
            return;

        ((RotateTransform)CompactMenuGearIcon.RenderTransform).BeginAnimation(
            RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        SyncSettingsMenu(menu.Items.OfType<MenuItem>());
        menu.PlacementTarget = sender as UIElement;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void SettingsMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menu)
            SyncSettingsMenu(menu.Items.OfType<MenuItem>());
    }

    private void SyncSettingsMenu(IEnumerable<MenuItem> items)
    {
        foreach (var item in items)
        {
            if (item.Tag is string settingName)
                item.IsChecked = GetSettingMenuValue(settingName);
        }
    }

    private bool GetSettingMenuValue(string settingName) => settingName switch
    {
        "AlwaysOnTop" => _viewModel.AlwaysOnTop,
        "CompactMode" => _viewModel.CompactMode,
        "DarkMode" => _viewModel.DarkMode,
        "RememberPdfPages" => _viewModel.Settings.RememberPdfPages,
        "ReopenLastFiles" => _viewModel.Settings.ReopenLastFiles,
        "TouchResizeBorder" => _viewModel.Settings.TouchResizeBorder,
        "ShowCornerMoveHandles" => _viewModel.Settings.ShowCornerMoveHandles,
        _ => throw new InvalidOperationException($"Unbekannte Einstellung im Menü: {settingName}")
    };

    private void SettingMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string settingName } item)
            return;

        var isChecked = item.IsChecked;
        switch (settingName)
        {
            case "AlwaysOnTop":
                _viewModel.AlwaysOnTop = isChecked;
                break;
            case "CompactMode":
                _viewModel.CompactMode = isChecked;
                break;
            case "DarkMode":
                _viewModel.DarkMode = isChecked;
                break;
            case "ReopenLastFiles":
                _viewModel.Settings.ReopenLastFiles = isChecked;
                break;
            default:
                throw new InvalidOperationException($"Unbekannte Einstellung im Menü: {settingName}");
        }

        PersistRecentSettings();
    }

    private void TabDropdownItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: ViewerTabViewModel tab })
            _viewModel.SelectedTab = tab;
    }

    private void UpdateTabLayout()
    {
        var availableWidth = TabsHost.ActualWidth;
        if (availableWidth <= 0)
            return;

        var count = _viewModel.Tabs.Count;
        var widthPerTab = count == 0 ? availableWidth : availableWidth / count;
        var compact = count > 0 && widthPerTab < 126;
        TabsList.Tag = compact;

        var tabWidth = compact ? 72 : Math.Clamp(widthPerTab - 4, 90, 220);
        for (var index = 0; index < count; index++)
        {
            if (TabsList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item)
                item.Width = tabWidth;
        }

        var requiredWidth = count * (tabWidth + 3);
        var hasOverflow = count > 0 && requiredWidth > availableWidth;
        TabsList.Visibility = hasOverflow ? Visibility.Collapsed : Visibility.Visible;
        TabsDropdownButton.Visibility = hasOverflow ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Window_DragEnter(object sender, DragEventArgs e) =>
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            OpenFiles(paths);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (e.Key == Key.Escape && _isCapturing)
        {
            CancelCapture();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.O)
            BrowseForFiles();
        else if (modifiers == ModifierKeys.Control && e.Key == Key.W)
            _viewModel.CloseTab(_viewModel.SelectedTab);
        else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.W)
            _viewModel.CloseAllTabs();
        else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.S)
            StartCapture();
        else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.C)
            CopyVisible();
        else if (modifiers == ModifierKeys.Control && e.Key == Key.C)
            CopyCurrentContent();
        else
            return;

        e.Handled = true;
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e) => BrowseForFiles();

    private void RecentFilesMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem menu)
            return;

        menu.Items.Clear();
        foreach (var path in _viewModel.Settings.RecentFiles.Take(10))
        {
            var item = new MenuItem
            {
                Header = Path.GetFileName(path),
                ToolTip = path,
                Tag = path
            };
            item.Click += RecentFile_Click;
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0)
            menu.Items.Add(new MenuItem
            {
                Header = LocalizationService.GetString("Menu_NoRecent"),
                IsEnabled = false
            });
    }

    private void RecentFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string path })
            OpenFiles([path]);
    }

    private void BrowseForFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = LocalizationService.GetString("OpenDialog_Title"),
            Filter = LocalizationService.GetString("OpenDialog_Filter"),
            Multiselect = true,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
            OpenFiles(dialog.FileNames);
    }

    private void CloseCurrent_Click(object sender, RoutedEventArgs e) =>
        _viewModel.CloseTab(_viewModel.SelectedTab);

    private void CloseAll_Click(object sender, RoutedEventArgs e) => _viewModel.CloseAllTabs();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ViewerTabViewModel tab })
            _viewModel.CloseTab(tab);
    }

    private ViewerTabViewModel? GetContextTab(object sender)
    {
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: ListBoxItem item } })
            return null;
        return item.DataContext as ViewerTabViewModel;
    }

    private void CloseContextTab_Click(object sender, RoutedEventArgs e) =>
        _viewModel.CloseTab(GetContextTab(sender));

    private void CloseOtherContextTabs_Click(object sender, RoutedEventArgs e) =>
        _viewModel.CloseOtherTabs(GetContextTab(sender));

    private void RevealContextTab_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetContextTab(sender);
        if (tab is null)
            return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{tab.Path}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_Explorer"), exception);
        }
    }

    private void CopyContextTabPath_Click(object sender, RoutedEventArgs e)
    {
        var tab = GetContextTab(sender);
        if (tab is null)
            return;

        try
        {
            ClipboardService.CopyText(tab.Path);
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_CopyPath"), exception);
        }
    }

    private void CopyVisible_Click(object sender, RoutedEventArgs e) => CopyVisible();

    private void CopyVisible()
    {
        if (_viewModel.SelectedTab is null)
            return;

        try
        {
            ClipboardService.CopyImage(ClipboardService.RenderElement(ViewerContent));
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_CopyVisible"), exception);
        }
    }

    private void CopyCurrentContent()
    {
        if (_viewModel.SelectedTab is null)
            return;

        try
        {
            if (_viewModel.SelectedTab.IsPdf && FindVisualChild<PdfViewer>(ViewerContent) is { } pdfViewer)
                pdfViewer.CopyText();
            else
                CopyVisible();
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_CopyContent"), exception);
        }
    }

    private void StartCapture_Click(object sender, RoutedEventArgs e) => StartCapture();

    private void Viewer_CaptureRequested(object sender, RoutedEventArgs e)
    {
        StartCapture();
        e.Handled = true;
    }

    private void StartCapture()
    {
        if (_viewModel.SelectedTab is null)
            return;

        CaptureRectangle.Visibility = Visibility.Collapsed;
        UpdateCaptureMask();
        CaptureOverlay.Visibility = Visibility.Visible;
        CaptureOverlay.CaptureMouse();
        _isCapturing = true;
    }

    private void Capture_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isCapturing)
            return;

        BeginCaptureSelection(e.GetPosition(CaptureOverlay));
        e.Handled = true;
    }

    private void Capture_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isCapturing || e.LeftButton != MouseButtonState.Pressed)
            return;

        UpdateCaptureSelection(e.GetPosition(CaptureOverlay));
    }

    private void Capture_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isCapturing || CaptureRectangle.Visibility != Visibility.Visible)
            return;

        CompleteCaptureSelection(e.GetPosition(CaptureOverlay));
        e.Handled = true;
    }

    private void Capture_TouchDown(object sender, TouchEventArgs e)
    {
        if (!_isCapturing || _captureTouchDevice is not null)
            return;

        _captureTouchDevice = e.TouchDevice;
        e.TouchDevice.Capture(CaptureOverlay);
        BeginCaptureSelection(e.GetTouchPoint(CaptureOverlay).Position);
        e.Handled = true;
    }

    private void Capture_TouchMove(object sender, TouchEventArgs e)
    {
        if (!_isCapturing || _captureTouchDevice != e.TouchDevice)
            return;

        UpdateCaptureSelection(e.GetTouchPoint(CaptureOverlay).Position);
        e.Handled = true;
    }

    private void Capture_TouchUp(object sender, TouchEventArgs e)
    {
        if (!_isCapturing || _captureTouchDevice != e.TouchDevice)
            return;

        UpdateCaptureSelection(e.GetTouchPoint(CaptureOverlay).Position);
        CompleteCaptureSelection(e.GetTouchPoint(CaptureOverlay).Position);
        e.Handled = true;
    }

    private void CaptureOverlay_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateCaptureMask();

    private void BeginCaptureSelection(Point start)
    {
        _captureStart = start;
        Canvas.SetLeft(CaptureRectangle, start.X);
        Canvas.SetTop(CaptureRectangle, start.Y);
        CaptureRectangle.Width = 0;
        CaptureRectangle.Height = 0;
        CaptureRectangle.Visibility = Visibility.Visible;
        UpdateCaptureMask();
    }

    private void UpdateCaptureSelection(Point current)
    {
        if (CaptureRectangle.Visibility != Visibility.Visible)
            BeginCaptureSelection(_captureStart);

        var left = Math.Clamp(Math.Min(_captureStart.X, current.X), 0, CaptureOverlay.ActualWidth);
        var top = Math.Clamp(Math.Min(_captureStart.Y, current.Y), 0, CaptureOverlay.ActualHeight);
        var right = Math.Clamp(Math.Max(_captureStart.X, current.X), 0, CaptureOverlay.ActualWidth);
        var bottom = Math.Clamp(Math.Max(_captureStart.Y, current.Y), 0, CaptureOverlay.ActualHeight);
        Canvas.SetLeft(CaptureRectangle, left);
        Canvas.SetTop(CaptureRectangle, top);
        CaptureRectangle.Width = right - left;
        CaptureRectangle.Height = bottom - top;
        UpdateCaptureMask();
    }

    private void UpdateCaptureMask()
    {
        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(new RectangleGeometry(
            new Rect(0, 0, CaptureOverlay.ActualWidth, CaptureOverlay.ActualHeight)));
        if (CaptureRectangle.Visibility == Visibility.Visible
            && CaptureRectangle.Width > 0
            && CaptureRectangle.Height > 0)
        {
            geometry.Children.Add(new RectangleGeometry(new Rect(
                Canvas.GetLeft(CaptureRectangle),
                Canvas.GetTop(CaptureRectangle),
                CaptureRectangle.Width,
                CaptureRectangle.Height)));
        }

        CaptureMask.Width = CaptureOverlay.ActualWidth;
        CaptureMask.Height = CaptureOverlay.ActualHeight;
        CaptureMask.Data = geometry;
    }

    private void CompleteCaptureSelection(Point end)
    {
        if (!_isCapturing || CaptureRectangle.Visibility != Visibility.Visible)
            return;

        UpdateCaptureSelection(end);
        var selection = new Rect(
            Canvas.GetLeft(CaptureRectangle),
            Canvas.GetTop(CaptureRectangle),
            CaptureRectangle.Width,
            CaptureRectangle.Height);
        FinishCapture();
        if (selection.Width < 2 || selection.Height < 2)
            return;

        try
        {
            var provider = FindVisualChild<IRegionCropProvider>(ViewerContent);
            var image = provider?.CreateCrop(selection, ViewerSurface)
                ?? ClipboardService.Crop(ClipboardService.RenderElement(ViewerContent), selection, ViewerSurface);
            ClipboardService.CopyImage(image);
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_Capture"), exception);
        }
    }

    private void CancelCapture() => FinishCapture();

    private void FinishCapture()
    {
        _isCapturing = false;
        if (_captureTouchDevice is not null)
        {
            CaptureOverlay.ReleaseTouchCapture(_captureTouchDevice);
            _captureTouchDevice = null;
        }
        CaptureOverlay.ReleaseMouseCapture();
        CaptureOverlay.Visibility = Visibility.Collapsed;
        CaptureRectangle.Visibility = Visibility.Collapsed;
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(_viewModel.Settings) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        _viewModel.Settings.ReopenLastFiles = dialog.ReopenLastFiles;
        _viewModel.Settings.CheckForUpdates = dialog.CheckForUpdates;
        _viewModel.SetRememberPdfPages(dialog.RememberPdfPages);
        _viewModel.Settings.TouchResizeBorder = dialog.TouchResizeBorder;
        _viewModel.Settings.ShowCornerMoveHandles = dialog.ShowCornerMoveHandles;
        _viewModel.AlwaysOnTop = dialog.AlwaysOnTop;
        _viewModel.DarkMode = dialog.DarkMode;
        _viewModel.CompactMode = dialog.CompactMode;
        _viewModel.Settings.Language = dialog.SelectedLanguage;
        LocalizationService.SetLanguage(dialog.SelectedLanguage);
        ApplyResizeBorder(dialog.TouchResizeBorder);
        SetCornerMoveHandlesVisibility(dialog.ShowCornerMoveHandles);
        try
        {
            _settingsService.Save(_viewModel.Settings);
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_SaveSettings"), exception);
        }
    }

    private void ApplyResizeBorder(bool touchFriendly)
    {
        var chrome = WindowChrome.GetWindowChrome(this);
        if (chrome is not null)
            chrome.ResizeBorderThickness = touchFriendly
                ? new Thickness(18, 18, 4, 18)
                : new Thickness(7);

        WindowFrame.Padding = touchFriendly ? new Thickness(4) : new Thickness(0);
        WindowFrame.BorderThickness = touchFriendly ? new Thickness(2) : new Thickness(0);
    }

    private void ApplyCompactMode(bool compactMode)
    {
        TitleBar.Visibility = compactMode ? Visibility.Collapsed : Visibility.Visible;
        TitleBarRow.Height = compactMode ? new GridLength(0) : new GridLength(42);
        CompactToolbar.Visibility = compactMode ? Visibility.Visible : Visibility.Collapsed;

        var chrome = WindowChrome.GetWindowChrome(this);
        if (chrome is not null)
            chrome.CaptionHeight = compactMode ? 0 : 42;

        ScheduleFloatingToolbarPositionUpdate();
    }

    private void ScheduleFloatingToolbarPositionUpdate()
    {
        if (!IsLoaded)
            return;

        Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(() =>
            {
                var toolbar = FindVisualChildByName<FrameworkElement>(ViewerContent, "FloatingToolbar");
                if (toolbar is not null)
                    FloatingToolbarLayout.Update(toolbar);
            }));
    }

    private void SetCornerMoveHandlesVisibility(bool show)
    {
        var visibility = show ? Visibility.Visible : Visibility.Collapsed;
        BottomLeftMoveHandle.Visibility = visibility;
        BottomRightMoveHandle.Visibility = visibility;
    }

    private void About_Click(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this,
            $"Floaty {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}\n{LocalizationService.GetString("About_Description")}",
            LocalizationService.GetString("Menu_About"), MessageBoxButton.OK, MessageBoxImage.Information);

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _settingsSaveTimer.Stop();
        if (WindowState == WindowState.Normal)
        {
            _viewModel.Settings.WindowWidth = Width;
            _viewModel.Settings.WindowHeight = Height;
            _viewModel.Settings.WindowLeft = Left;
            _viewModel.Settings.WindowTop = Top;
        }

        PersistRecentSettings();
    }

    private void PersistRecentSettings()
    {
        _viewModel.SaveRecentFiles();
        try
        {
            _settingsService.Save(_viewModel.Settings);
        }
        catch (Exception exception)
        {
            ShowActionError(LocalizationService.GetString("Error_SaveSettings"), exception);
        }
    }

    private void ShowActionError(string message, Exception exception) =>
        MessageBox.Show(this, $"{message}\n\n{exception.Message}", "Floaty",
            MessageBoxButton.OK, MessageBoxImage.Error);

    private static T? FindVisualChild<T>(DependencyObject root) where T : class
    {
        if (root is T match)
            return match;

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var result = FindVisualChild<T>(VisualTreeHelper.GetChild(root, index));
            if (result is not null)
                return result;
        }

        return null;
    }

    private static T? FindVisualChildByName<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        if (root is T match && string.Equals(match.Name, name, StringComparison.Ordinal))
            return match;

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var result = FindVisualChildByName<T>(VisualTreeHelper.GetChild(root, index), name);
            if (result is not null)
                return result;
        }

        return null;
    }
}
