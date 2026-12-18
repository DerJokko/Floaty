using System.Collections.ObjectModel;
using System.IO;
using Floaty.Models;
using Floaty.Services;

namespace Floaty.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private readonly List<ViewerTabViewModel> _recentTabs = [];
    private ViewerTabViewModel? _selectedTab;
    private bool _alwaysOnTop;
    private bool _darkMode;
    private bool _compactMode;
    private bool _showFloatingToolbars = true;

    public MainViewModel(AppSettings settings)
    {
        Settings = settings;
        _alwaysOnTop = settings.AlwaysOnTop;
        _darkMode = settings.DarkMode;
        _compactMode = settings.CompactMode;
    }

    public ObservableCollection<ViewerTabViewModel> Tabs { get; } = [];
    public AppSettings Settings { get; }
    public event Action<string>? ErrorOccurred;

    public ViewerTabViewModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (!SetProperty(ref _selectedTab, value) || value is null)
                return;

            _recentTabs.Remove(value);
            _recentTabs.Insert(0, value);
        }
    }

    public bool AlwaysOnTop
    {
        get => _alwaysOnTop;
        set
        {
            if (SetProperty(ref _alwaysOnTop, value))
                Settings.AlwaysOnTop = value;
        }
    }

    public bool DarkMode
    {
        get => _darkMode;
        set
        {
            if (SetProperty(ref _darkMode, value))
                Settings.DarkMode = value;
        }
    }

    public bool CompactMode
    {
        get => _compactMode;
        set
        {
            if (SetProperty(ref _compactMode, value))
                Settings.CompactMode = value;
        }
    }

    public bool ShowFloatingToolbars
    {
        get => _showFloatingToolbars;
        set => SetProperty(ref _showFloatingToolbars, value);
    }

    public async Task OpenFilesAsync(IEnumerable<string> paths)
    {
        var failures = new List<string>();
        var inputPaths = paths.ToArray();
        foreach (var path in inputPaths)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                failures.Add($"{path}: {LocalizationService.GetString("Error_FileNotFound")}");
            else if (!Directory.Exists(path) && !FileService.TryGetKind(path, out _))
                failures.Add($"{path}: {LocalizationService.GetString("Error_UnsupportedFile")}");
        }

        try
        {
            foreach (var path in FileService.ExpandPaths(inputPaths))
            {
                try
                {
                    if (!File.Exists(path) || !FileService.TryGetKind(path, out var kind))
                        continue;

                    var fullPath = Path.GetFullPath(path);
                    var lastPdfPageIndex = kind == DocumentKind.Pdf
                        && Settings.RememberPdfPages
                        && Settings.PdfPagePositions.TryGetValue(fullPath, out var savedPageIndex)
                            ? savedPageIndex
                            : 0;
                    var lastPdfScrollPosition = kind == DocumentKind.Pdf
                        && Settings.RememberPdfPages
                        && Settings.PdfScrollPositions.TryGetValue(fullPath, out var savedScrollPosition)
                            ? savedScrollPosition
                            : (double?)null;
                    var tab = new ViewerTabViewModel(
                        path,
                        kind,
                        lastPdfPageIndex,
                        lastPdfScrollPosition);
                    tab.PropertyChanged += Tab_PropertyChanged;
                    if (kind == DocumentKind.Image)
                        tab.Image = await ImageService.LoadAsync(path);

                    Tabs.Add(tab);
                    SelectedTab = tab;
                    RecordRecentFile(tab.Path);
                    SavePdfPagePosition(tab);
                }
                catch (Exception exception) when (exception is IOException
                    or UnauthorizedAccessException
                    or InvalidDataException
                    or NotSupportedException
                    or FormatException
                    or ArgumentException)
                {
                    failures.Add($"{path}: {exception.Message}");
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            failures.Add(exception.Message);
        }

        if (failures.Count > 0)
            ErrorOccurred?.Invoke(
                $"{LocalizationService.GetString("Error_SomeFilesOpen")}\n\n{string.Join("\n", failures)}");
    }

    public void CloseTab(ViewerTabViewModel? tab)
    {
        if (tab is null || !Tabs.Contains(tab))
            return;

        var wasSelected = ReferenceEquals(SelectedTab, tab);
        var index = Tabs.IndexOf(tab);
        var previousTab = _recentTabs.FirstOrDefault(candidate =>
            !ReferenceEquals(candidate, tab) && Tabs.Contains(candidate));
        SavePdfPagePosition(tab);
        Tabs.Remove(tab);
        _recentTabs.Remove(tab);
        if (wasSelected)
            SelectedTab = previousTab
                ?? (Tabs.Count == 0 ? null : Tabs[Math.Min(index, Tabs.Count - 1)]);
    }

    public void CloseOtherTabs(ViewerTabViewModel? keep)
    {
        if (keep is null || !Tabs.Contains(keep))
            return;

        foreach (var tab in Tabs.Where(tab => !ReferenceEquals(tab, keep)).ToArray())
        {
            SavePdfPagePosition(tab);
            Tabs.Remove(tab);
            _recentTabs.Remove(tab);
        }
        SelectedTab = keep;
        _recentTabs.RemoveAll(tab => !Tabs.Contains(tab));
        _recentTabs.Remove(keep);
        _recentTabs.Insert(0, keep);
    }

    public void CloseAllTabs()
    {
        foreach (var tab in Tabs)
            SavePdfPagePosition(tab);
        Tabs.Clear();
        _recentTabs.Clear();
        SelectedTab = null;
    }

    public void SaveRecentFiles()
    {
        Settings.LastFiles = Tabs.Select(tab => tab.Path).ToList();
        foreach (var tab in Tabs)
            SavePdfPagePosition(tab);
    }

    public void SetRememberPdfPages(bool remember)
    {
        if (Settings.RememberPdfPages == remember)
            return;

        Settings.RememberPdfPages = remember;
        if (remember)
        {
            foreach (var tab in Tabs)
                SavePdfPagePosition(tab);
        }
        else
        {
            Settings.PdfPagePositions.Clear();
            Settings.PdfScrollPositions.Clear();
        }
    }

    private void Tab_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is ViewerTabViewModel tab
            && (e.PropertyName == nameof(ViewerTabViewModel.LastPdfPageIndex)
                || e.PropertyName == nameof(ViewerTabViewModel.LastPdfScrollPosition)))
        {
            SavePdfPagePosition(tab);
        }
    }

    private void SavePdfPagePosition(ViewerTabViewModel tab)
    {
        if (Settings.RememberPdfPages && tab.IsPdf)
        {
            Settings.PdfPagePositions[tab.Path] = tab.LastPdfPageIndex;
            if (tab.LastPdfScrollPosition is { } scrollPosition)
                Settings.PdfScrollPositions[tab.Path] = scrollPosition;
        }
    }

    private void RecordRecentFile(string path)
    {
        Settings.RecentFiles.RemoveAll(recentPath =>
            string.Equals(recentPath, path, StringComparison.OrdinalIgnoreCase));
        Settings.RecentFiles.Insert(0, path);
        if (Settings.RecentFiles.Count > 10)
            Settings.RecentFiles.RemoveRange(10, Settings.RecentFiles.Count - 10);
    }
}
