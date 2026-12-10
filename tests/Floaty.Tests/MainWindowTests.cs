using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Data;
using Floaty.Models;
using Floaty.Services;
using Floaty.ViewModels;

namespace Floaty.Tests;

[CollectionDefinition("WPF UI", DisableParallelization = true)]
public sealed class WpfUiTestCollection
{
}

[Collection("WPF UI")]
public sealed class MainWindowTests
{
    [Fact]
    public void MainWindowBindsTopmostAppliesThemeAndPreservesTouchResizeAreaOnStaThread()
    {
        Exception? initializationError = null;
        var thread = new Thread(() =>
        {
            try
            {
                var application = new App();
                application.InitializeComponent();
                var settingsDirectory = Path.Combine(Path.GetTempPath(), $"FloatyWindowTests-{Guid.NewGuid():N}");
                Directory.CreateDirectory(settingsDirectory);
                MainWindow? window = null;
                try
                {
                    window = new MainWindow(
                        new AppSettings { AlwaysOnTop = false, TouchResizeBorder = true },
                        new SettingsService(Path.Combine(settingsDirectory, "settings.json")));
                    var binding = BindingOperations.GetBindingExpression(window, Window.TopmostProperty);
                    if (binding is null || window.DataContext is not MainViewModel viewModel)
                        throw new InvalidOperationException("Topmost is not bound to the view model.");

                    var frame = window.FindName("WindowFrame") as System.Windows.Controls.Border;
                    var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
                    if (frame is null
                        || frame.BorderThickness.Left != 2
                        || frame.Padding.Left != 4
                        || frame.BorderThickness.Left + frame.Padding.Left != 6
                        || chrome?.ResizeBorderThickness.Left != 18)
                    {
                        throw new InvalidOperationException("The touch resize frame changed its size or hit area.");
                    }

                    var floatingToolbarsToggle = window.FindName("FloatingToolbarsToggle") as System.Windows.Controls.Primitives.ToggleButton;
                    binding.UpdateTarget();
                    if (window.Topmost)
                        throw new InvalidOperationException("Topmost should follow its initial false setting.");

                    window.Show();
                    window.UpdateLayout();
                    if (floatingToolbarsToggle?.IsChecked != true)
                        throw new InvalidOperationException("Floating toolbars should be visible by default.");

                    floatingToolbarsToggle.IsChecked = false;
                    if (viewModel.ShowFloatingToolbars)
                        throw new InvalidOperationException("The toolbar toggle did not hide the floating toolbars.");

                    viewModel.ShowFloatingToolbars = true;
                    if (floatingToolbarsToggle.IsChecked != true)
                        throw new InvalidOperationException("The toolbar toggle did not reflect the visible state.");

                    viewModel.AlwaysOnTop = true;
                    binding.UpdateTarget();
                    if (!window.Topmost)
                        throw new InvalidOperationException("Topmost did not turn on with its setting.");

                    viewModel.AlwaysOnTop = false;
                    binding.UpdateTarget();
                    if (window.Topmost)
                        throw new InvalidOperationException("Topmost did not turn off with its setting.");

                    viewModel.DarkMode = false;
                    if (((System.Windows.Media.SolidColorBrush)application.Resources["PanelBackground"]).Color
                        != System.Windows.Media.Colors.White)
                    {
                        throw new InvalidOperationException("Light mode did not update the menu surface.");
                    }
                    if (((System.Windows.Media.SolidColorBrush)application.Resources[SystemColors.MenuBrushKey]).Color
                        != System.Windows.Media.Colors.White)
                    {
                        throw new InvalidOperationException("Light mode did not update the native menu popup surface.");
                    }

                    viewModel.DarkMode = true;
                    if (((System.Windows.Media.SolidColorBrush)application.Resources[SystemColors.MenuBrushKey]).Color
                        != System.Windows.Media.Color.FromRgb(0x22, 0x23, 0x28))
                    {
                        throw new InvalidOperationException("Dark mode did not update the native menu popup surface.");
                    }

                    PdfiumTests.VerifyPdfViewerRendersVisiblePageOf250PageDocument();
                }
                finally
                {
                    window?.Close();
                    Directory.Delete(settingsDirectory, recursive: true);
                }
            }
            catch (Exception exception)
            {
                initializationError = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);

        thread.Start();
        thread.Join();

        Assert.Null(initializationError);
    }
}
