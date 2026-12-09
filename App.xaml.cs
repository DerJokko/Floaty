using System.IO;
using System.Threading;
using System.Windows;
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
                        $"Die laufende Floaty-Instanz konnte die Dateien nicht übernehmen.\n\n{exception.Message}",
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
                    $"Die Einstellungen konnten nicht geladen werden. Die Standardwerte werden verwendet.\n\n{exception.Message}",
                    "Floaty",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                settings = new AppSettings();
            }

            var window = new MainWindow(settings, settingsService);
            MainWindow = window;
            window.Show();

            _singleInstanceService = new SingleInstanceService();
            _singleInstanceService.Error += exception =>
                Dispatcher.BeginInvoke(() => MessageBox.Show(
                    $"Fehler beim Empfangen geöffneter Dateien:\n\n{exception.Message}",
                    "Floaty",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error));
            _ = _singleInstanceService.ListenAsync(
                paths => Dispatcher.BeginInvoke(() => window.OpenFiles(paths)));

            if (e.Args.Length > 0)
                window.OpenFiles(e.Args);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Floaty konnte nicht gestartet werden.\n\n{exception.Message}",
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
}

