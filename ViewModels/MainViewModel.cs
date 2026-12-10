using System.Collections.ObjectModel;
using System.IO;
using Floaty.Models;
using Floaty.Services;

namespace Floaty.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private ViewerTabViewModel? _selectedTab;
    private bool _alwaysOnTop;
    private bool _darkMode;
    private bool _showFloatingToolbars = true;

    public MainViewModel(AppSettings settings)
    {
        Settings = settings;
        _alwaysOnTop = settings.AlwaysOnTop;
        _darkMode = settings.DarkMode;
    }

    public ObservableCollection<ViewerTabViewModel> Tabs { get; } = [];
    public AppSettings Settings { get; }
    public event Action<string>? ErrorOccurred;

    public ViewerTabViewModel? SelectedTab
    {
        get => _selectedTab;
        set => SetProperty(ref _selectedTab, value);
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
                failures.Add($"{path}: Datei oder Ordner nicht gefunden.");
            else if (!Directory.Exists(path) && !FileService.TryGetKind(path, out _))
                failures.Add($"{path}: Dateiformat wird nicht unterstützt.");
        }

        try
        {
            foreach (var path in FileService.ExpandPaths(inputPaths))
            {
                try
                {
                    if (!File.Exists(path) || !FileService.TryGetKind(path, out var kind))
                        continue;

                    var tab = new ViewerTabViewModel(path, kind);
                    if (kind == DocumentKind.Image)
                        tab.Image = await ImageService.LoadAsync(path);

                    Tabs.Add(tab);
                    SelectedTab = tab;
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
            ErrorOccurred?.Invoke("Einige Dateien konnten nicht geöffnet werden:\n\n" + string.Join("\n", failures));
    }

    public void CloseTab(ViewerTabViewModel? tab)
    {
        if (tab is null || !Tabs.Contains(tab))
            return;

        var index = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        if (ReferenceEquals(SelectedTab, tab))
            SelectedTab = Tabs.Count == 0 ? null : Tabs[Math.Min(index, Tabs.Count - 1)];
    }

    public void CloseOtherTabs(ViewerTabViewModel? keep)
    {
        if (keep is null || !Tabs.Contains(keep))
            return;

        foreach (var tab in Tabs.Where(tab => !ReferenceEquals(tab, keep)).ToArray())
            Tabs.Remove(tab);
        SelectedTab = keep;
    }

    public void CloseAllTabs()
    {
        Tabs.Clear();
        SelectedTab = null;
    }

    public void SaveRecentFiles()
    {
        Settings.LastFiles = Tabs.Select(tab => tab.Path).ToList();
    }
}
