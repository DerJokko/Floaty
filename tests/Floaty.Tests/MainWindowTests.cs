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
                        new AppSettings
                        {
                            AlwaysOnTop = false,
                            TouchResizeBorder = true,
                            CheckForUpdates = false
                        },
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
                        || chrome?.ResizeBorderThickness.Left != 18
                        || chrome.ResizeBorderThickness.Right != 4)
                    {
                        throw new InvalidOperationException("The touch resize frame changed its size or hit area.");
                    }

                    var floatingToolbarsToggle = window.FindName("FloatingToolbarsToggle") as System.Windows.Controls.Primitives.ToggleButton;
                    var titleBar = window.FindName("TitleBar") as System.Windows.FrameworkElement;
                    var compactToolbar = window.FindName("CompactToolbar") as System.Windows.FrameworkElement;
                    var compactModeMenuItem = window.FindName("CompactModeMenuItem") as System.Windows.Controls.MenuItem;
                    var viewMenuItem = window.FindName("ViewMenuItem") as System.Windows.Controls.MenuItem;
                    var compactMenuButton = window.FindName("CompactMenuButton") as System.Windows.Controls.Button;
                    var compactMenuGearIcon = window.FindName("CompactMenuGearIcon") as System.Windows.Controls.TextBlock;
                    var compactFloatingToolbarsToggle = window.FindName("CompactFloatingToolbarsToggle") as System.Windows.Controls.Primitives.ToggleButton;
                    var compactAlwaysOnTopToggle = window.FindName("CompactAlwaysOnTopToggle") as System.Windows.Controls.Primitives.ToggleButton;
                    var compactAlwaysOnTopIndicator = window.FindName("CompactAlwaysOnTopIndicator") as System.Windows.Shapes.Ellipse;
                    var compactToolbarsHiddenIndicator = window.FindName("CompactToolbarsHiddenIndicator") as System.Windows.Shapes.Path;
                    var compactLeftMenu = window.FindName("CompactLeftMenu") as System.Windows.Controls.Border;
                    var compactRightMenu = window.FindName("CompactRightMenu") as System.Windows.Controls.Border;
                    binding.UpdateTarget();
                    if (window.Topmost
                        || titleBar is null
                        || compactToolbar is null
                        || compactModeMenuItem is null
                        || viewMenuItem is null
                        || compactMenuButton is null
                        || compactMenuGearIcon is null
                        || compactFloatingToolbarsToggle is null
                        || compactAlwaysOnTopToggle is null
                        || compactAlwaysOnTopIndicator is null
                        || compactToolbarsHiddenIndicator is null
                        || compactLeftMenu is null
                        || compactRightMenu is null)
                    {
                        throw new InvalidOperationException("Topmost should follow its initial false setting.");
                    }

                    window.Show();
                    window.UpdateLayout();
                    if (floatingToolbarsToggle?.IsChecked != true)
                        throw new InvalidOperationException("Floating toolbars should be visible by default.");
                    var advancedSettingTags = new[]
                    {
                        "RememberPdfPages",
                        "TouchResizeBorder",
                        "ShowCornerMoveHandles"
                    };
                    if (viewMenuItem.Items.OfType<System.Windows.Controls.MenuItem>()
                            .Any(item => item.Tag is string tag && advancedSettingTags.Contains(tag))
                        || compactMenuButton.ContextMenu?.Items
                            .OfType<System.Windows.Controls.MenuItem>()
                            .Any(item => item.Tag is string tag && advancedSettingTags.Contains(tag)) == true)
                    {
                        throw new InvalidOperationException("Advanced settings should not appear in the dropdown menus.");
                    }

                    LocalizationService.SetLanguage("en");
                    if (!string.Equals(compactModeMenuItem.Header as string, "Use compact mode", StringComparison.Ordinal))
                        throw new InvalidOperationException("The menu did not update to the selected language.");
                    LocalizationService.SetLanguage("de");

                    var settingsWindow = new Floaty.Views.SettingsWindow(viewModel.Settings) { Owner = window };
                    settingsWindow.Show();
                    settingsWindow.UpdateLayout();
                    if (settingsWindow.FindName("RememberPdfPagesCheckBox") is null
                        || settingsWindow.FindName("TouchResizeBorderCheckBox") is null
                        || settingsWindow.FindName("ShowCornerMoveHandlesCheckBox") is null
                        || settingsWindow.FindName("CheckForUpdatesCheckBox") is null)
                    {
                        throw new InvalidOperationException("Advanced settings are missing from the all-settings dialog.");
                    }
                    if (settingsWindow.FindName("CheckForUpdatesCheckBox")
                            is not System.Windows.Controls.CheckBox updateChecks
                        || updateChecks.IsChecked != false)
                    {
                        throw new InvalidOperationException("The update-check setting was not loaded into the dialog.");
                    }
                    var languageComboBox = settingsWindow.FindName("LanguageComboBox") as System.Windows.Controls.ComboBox;
                    if (languageComboBox is null)
                        throw new InvalidOperationException("The language selector was not found.");
                    if (languageComboBox.Template.FindName("ComboBoxSurface", languageComboBox)
                            is not System.Windows.Controls.Border comboBoxSurface
                        || comboBoxSurface.Background is not System.Windows.Media.SolidColorBrush comboBoxBackground
                        || comboBoxBackground.Color
                            != ((System.Windows.Media.SolidColorBrush)application.Resources["ControlBackground"]).Color)
                    {
                        throw new InvalidOperationException("The language selector does not use the themed dark surface.");
                    }
                    languageComboBox.IsDropDownOpen = true;
                    settingsWindow.UpdateLayout();
                    if (languageComboBox.Template.FindName("PART_Popup", languageComboBox)
                            is not System.Windows.Controls.Primitives.Popup languagePopup
                        || languagePopup.Child is not System.Windows.Controls.Border dropdownSurface
                        || Math.Abs(dropdownSurface.ActualWidth - languageComboBox.ActualWidth) > 1
                        || languageComboBox.Items[1] is not System.Windows.Controls.ComboBoxItem englishItem
                        || englishItem.Template.FindName("ItemSurface", englishItem)
                            is not System.Windows.Controls.Border englishSurface
                        || englishSurface.Background is not System.Windows.Media.SolidColorBrush englishBackground
                        || englishBackground.Color
                            != ((System.Windows.Media.SolidColorBrush)application.Resources["PanelBackground"]).Color)
                    {
                        throw new InvalidOperationException("The language dropdown items do not use the themed popup surface.");
                    }
                    languageComboBox.IsDropDownOpen = false;
                    languageComboBox.SelectedValue = "en";
                    if (settingsWindow.SelectedLanguage != "en")
                        throw new InvalidOperationException("The language selector did not retain the selected language.");
                    settingsWindow.Close();

                    floatingToolbarsToggle.IsChecked = false;
                    if (viewModel.ShowFloatingToolbars)
                        throw new InvalidOperationException("The toolbar toggle did not hide the floating toolbars.");

                    viewModel.ShowFloatingToolbars = true;
                    if (floatingToolbarsToggle.IsChecked != true)
                        throw new InvalidOperationException("The toolbar toggle did not reflect the visible state.");

                    compactModeMenuItem.IsChecked = true;
                    compactModeMenuItem.RaiseEvent(new RoutedEventArgs(
                        System.Windows.Controls.MenuItem.ClickEvent,
                        compactModeMenuItem));
                    window.UpdateLayout();
                    if (titleBar.Visibility != Visibility.Collapsed
                        || compactToolbar.Visibility != Visibility.Visible
                        || System.Windows.Shell.WindowChrome.GetWindowChrome(window)?.CaptionHeight != 0
                        || viewModel.Settings.CompactMode != true)
                    {
                        throw new InvalidOperationException("Compact mode did not replace the regular title bar.");
                    }

                    if (window.MinWidth < compactLeftMenu.ActualWidth + compactRightMenu.ActualWidth + 24)
                        throw new InvalidOperationException("The minimum window width is too small for the compact menu blocks.");

                    window.Width = window.MinWidth;
                    window.UpdateLayout();
                    var leftMenuBounds = compactLeftMenu.TransformToAncestor(window)
                        .TransformBounds(new Rect(compactLeftMenu.RenderSize));
                    var rightMenuBounds = compactRightMenu.TransformToAncestor(window)
                        .TransformBounds(new Rect(compactRightMenu.RenderSize));
                    if (leftMenuBounds.Right > rightMenuBounds.Left)
                        throw new InvalidOperationException("The compact menu blocks overlap at minimum window width.");
                    window.Width = 720;
                    window.UpdateLayout();

                    compactMenuButton.RaiseEvent(new RoutedEventArgs(
                        System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
                        compactMenuButton));
                    if (!compactMenuGearIcon.RenderTransform.HasAnimatedProperties
                        || compactMenuButton.ContextMenu?.IsOpen != true)
                    {
                        throw new InvalidOperationException("The compact menu did not open with a rotating gear icon.");
                    }
                    compactMenuButton.ContextMenu.IsOpen = false;

                    viewModel.AlwaysOnTop = true;
                    viewModel.ShowFloatingToolbars = false;
                    window.UpdateLayout();
                    if (compactAlwaysOnTopToggle.IsChecked != true
                        || compactAlwaysOnTopIndicator.VerticalAlignment != VerticalAlignment.Top
                        || compactToolbarsHiddenIndicator.Visibility != Visibility.Visible)
                    {
                        throw new InvalidOperationException("Compact toolbar icons did not reflect the active settings.");
                    }

                    viewModel.AlwaysOnTop = false;
                    viewModel.ShowFloatingToolbars = true;
                    window.UpdateLayout();
                    if (compactAlwaysOnTopToggle.IsChecked != false
                        || compactAlwaysOnTopIndicator.VerticalAlignment != VerticalAlignment.Bottom
                        || compactToolbarsHiddenIndicator.Visibility != Visibility.Collapsed)
                    {
                        throw new InvalidOperationException("Compact toolbar icons did not reset with the settings.");
                    }

                    compactModeMenuItem.IsChecked = false;
                    compactModeMenuItem.RaiseEvent(new RoutedEventArgs(
                        System.Windows.Controls.MenuItem.ClickEvent,
                        compactModeMenuItem));
                    window.UpdateLayout();
                    if (titleBar.Visibility != Visibility.Visible
                        || compactToolbar.Visibility != Visibility.Collapsed
                        || System.Windows.Shell.WindowChrome.GetWindowChrome(window)?.CaptionHeight != 42)
                    {
                        throw new InvalidOperationException("The regular title bar was not restored when compact mode ended.");
                    }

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
