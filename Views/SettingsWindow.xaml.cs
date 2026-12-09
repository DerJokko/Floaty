using System.Windows;
using Floaty.Models;

namespace Floaty.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        AlwaysOnTopCheckBox.IsChecked = settings.AlwaysOnTop;
        ReopenLastFilesCheckBox.IsChecked = settings.ReopenLastFiles;
    }

    public bool AlwaysOnTop => AlwaysOnTopCheckBox.IsChecked == true;
    public bool ReopenLastFiles => ReopenLastFilesCheckBox.IsChecked == true;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
