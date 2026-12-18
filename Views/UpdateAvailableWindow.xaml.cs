using System.Windows;
using Floaty.Services;

namespace Floaty.Views;

public enum UpdatePromptAction
{
    None,
    Download,
    LaterToday,
    SkipVersion
}

public partial class UpdateAvailableWindow : Window
{
    public UpdateAvailableWindow(string installedVersion, string availableVersion)
    {
        InitializeComponent();
        CurrentVersionText.Text = LocalizationService.Format(
            "Update_InstalledVersion",
            installedVersion);
        AvailableVersionText.Text = LocalizationService.Format(
            "Update_AvailableVersion",
            availableVersion);
    }

    public UpdatePromptAction Action { get; private set; }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Download_Click(object sender, RoutedEventArgs e) =>
        Complete(UpdatePromptAction.Download);

    private void LaterToday_Click(object sender, RoutedEventArgs e) =>
        Complete(UpdatePromptAction.LaterToday);

    private void SkipVersion_Click(object sender, RoutedEventArgs e) =>
        Complete(UpdatePromptAction.SkipVersion);

    private void Complete(UpdatePromptAction action)
    {
        Action = action;
        DialogResult = true;
    }
}
