using System.Windows;
using Floaty.Models;

namespace Floaty.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        AlwaysOnTopCheckBox.IsChecked = settings.AlwaysOnTop;
        DarkModeCheckBox.IsChecked = settings.DarkMode;
        CompactModeCheckBox.IsChecked = settings.CompactMode;
        ReopenLastFilesCheckBox.IsChecked = settings.ReopenLastFiles;
        CheckForUpdatesCheckBox.IsChecked = settings.CheckForUpdates;
        RememberPdfPagesCheckBox.IsChecked = settings.RememberPdfPages;
        TouchResizeBorderCheckBox.IsChecked = settings.TouchResizeBorder;
        ShowCornerMoveHandlesCheckBox.IsChecked = settings.ShowCornerMoveHandles;
        LanguageComboBox.SelectedValue = settings.Language;
        if (LanguageComboBox.SelectedItem is null)
            LanguageComboBox.SelectedValue = "de";
    }

    public bool AlwaysOnTop => AlwaysOnTopCheckBox.IsChecked == true;
    public bool DarkMode => DarkModeCheckBox.IsChecked == true;
    public bool CompactMode => CompactModeCheckBox.IsChecked == true;
    public bool ReopenLastFiles => ReopenLastFilesCheckBox.IsChecked == true;
    public bool CheckForUpdates => CheckForUpdatesCheckBox.IsChecked == true;
    public bool RememberPdfPages => RememberPdfPagesCheckBox.IsChecked == true;
    public bool TouchResizeBorder => TouchResizeBorderCheckBox.IsChecked == true;
    public bool ShowCornerMoveHandles => ShowCornerMoveHandlesCheckBox.IsChecked == true;
    public string SelectedLanguage => LanguageComboBox.SelectedValue as string ?? "de";

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
