using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Floaty.Models;
using Floaty.Services;

namespace Floaty;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private SingleInstanceService? _singleInstanceService;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            LocalizationService.SetLanguage("de");
            _instanceMutex = new Mutex(initiallyOwned: true, "Local\\Floaty.Viewer.Singleton", out var isPrimary);
            if (!isPrimary)
            {
                try
                {
                    await SingleInstanceService.ForwardArgumentsAsync(e.Args);
                }
                catch (Exception exception)
                {
                    MessageBox.Show(
                        $"{LocalizationService.GetString("Error_StartupForward")}\n\n{exception.Message}",
                        "Floaty",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }

                Shutdown();
                return;
            }

            var settingsService = new SettingsService();
            AppSettings settings;
            try
            {
                settings = settingsService.Load();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
            {
                MessageBox.Show(
                    $"{LocalizationService.GetString("Error_LoadSettings")}\n\n{exception.Message}",
                    "Floaty",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                settings = new AppSettings();
            }

            LocalizationService.SetLanguage(settings.Language);
            settings.Language = LocalizationService.CurrentLanguage;
            ApplyTheme(settings.DarkMode);
            var window = new MainWindow(settings, settingsService);
            MainWindow = window;
            window.Show();

            _singleInstanceService = new SingleInstanceService();
            _singleInstanceService.Error += exception =>
                Dispatcher.BeginInvoke(() => MessageBox.Show(
                    $"{LocalizationService.GetString("Error_ReceiveFiles")}\n\n{exception.Message}",
                    "Floaty",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error));
            _ = _singleInstanceService.ListenAsync(
                paths => Dispatcher.BeginInvoke(() => window.OpenFiles(paths)));

            if (e.Args.Length > 0 && !e.Args.Any(argument => argument.StartsWith("--", StringComparison.Ordinal)))
                window.OpenFiles(e.Args);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"{LocalizationService.GetString("Error_Startup")}\n\n{exception.Message}",
                "Floaty",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceService?.Dispose();
        if (_instanceMutex is not null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // The mutex was not acquired by this process.
            }

            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }

    public void ApplyTheme(bool isDarkMode)
    {
        var palette = isDarkMode
            ? new Dictionary<string, Color>
            {
                ["WindowBackground"] = Color.FromRgb(0x19, 0x1A, 0x1D),
                ["PanelBackground"] = Color.FromRgb(0x22, 0x23, 0x28),
                ["ToolbarBackground"] = Color.FromRgb(0x20, 0x21, 0x26),
                ["ContentBackground"] = Color.FromRgb(0x20, 0x21, 0x26),
                ["ForegroundBrush"] = Color.FromRgb(0xE9, 0xEA, 0xF0),
                ["MutedForegroundBrush"] = Color.FromRgb(0x9A, 0x9D, 0xA8),
                ["AccentBrush"] = Color.FromRgb(0x7C, 0x9D, 0xFF),
                ["ResizeFrameBrush"] = Color.FromRgb(0x16, 0x3B, 0x73),
                ["SurfaceBorderBrush"] = Color.FromRgb(0x41, 0x43, 0x4D),
                ["ControlBackground"] = Color.FromRgb(0x30, 0x31, 0x38),
                ["ControlHoverBackground"] = Color.FromRgb(0x41, 0x43, 0x4D),
                ["ControlPressedBackground"] = Color.FromRgb(0x4B, 0x4E, 0x5A),
                ["TabBackground"] = Color.FromRgb(0x25, 0x26, 0x2B),
                ["TabSelectedBackground"] = Color.FromRgb(0x34, 0x36, 0x3E),
                ["TabHoverBackground"] = Color.FromRgb(0x3A, 0x3C, 0x44),
                ["DangerBackground"] = Color.FromRgb(0x45, 0x30, 0x34),
                ["MenuHighlightBackground"] = Color.FromRgb(0x41, 0x43, 0x4D),
                ["FloatingToolbarBackground"] = Color.FromArgb(0xE6, 0x22, 0x23, 0x28)
            }
            : new Dictionary<string, Color>
            {
                ["WindowBackground"] = Color.FromRgb(0xF5, 0xF5, 0xF7),
                ["PanelBackground"] = Color.FromRgb(0xFF, 0xFF, 0xFF),
                ["ToolbarBackground"] = Color.FromRgb(0xE6, 0xE7, 0xEB),
                ["ContentBackground"] = Color.FromRgb(0xFF, 0xFF, 0xFF),
                ["ForegroundBrush"] = Color.FromRgb(0x22, 0x23, 0x2A),
                ["MutedForegroundBrush"] = Color.FromRgb(0x62, 0x65, 0x70),
                ["AccentBrush"] = Color.FromRgb(0x48, 0x6B, 0xD6),
                ["ResizeFrameBrush"] = Color.FromRgb(0x78, 0xB8, 0xFF),
                ["SurfaceBorderBrush"] = Color.FromRgb(0xB9, 0xBB, 0xC4),
                ["ControlBackground"] = Color.FromRgb(0xEC, 0xEE, 0xF2),
                ["ControlHoverBackground"] = Color.FromRgb(0xDD, 0xE0, 0xE8),
                ["ControlPressedBackground"] = Color.FromRgb(0xD0, 0xD4, 0xDF),
                ["TabBackground"] = Color.FromRgb(0xE6, 0xE7, 0xEB),
                ["TabSelectedBackground"] = Color.FromRgb(0xFF, 0xFF, 0xFF),
                ["TabHoverBackground"] = Color.FromRgb(0xD8, 0xDA, 0xE2),
                ["DangerBackground"] = Color.FromRgb(0xF2, 0xDD, 0xDE),
                ["MenuHighlightBackground"] = Color.FromRgb(0xD9, 0xE1, 0xF7),
                ["FloatingToolbarBackground"] = Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)
            };

        foreach (var (key, color) in palette)
            Resources[key] = new SolidColorBrush(color);

        Resources[SystemColors.MenuBrushKey] = Resources["PanelBackground"];
        Resources[SystemColors.MenuTextBrushKey] = Resources["ForegroundBrush"];
        Resources[SystemColors.HighlightBrushKey] = Resources["MenuHighlightBackground"];
        Resources[SystemColors.HighlightTextBrushKey] = Resources["ForegroundBrush"];
    }
}

