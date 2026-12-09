using System.Threading;
using Floaty.Models;
using Floaty.Services;

namespace Floaty.Tests;

public sealed class MainWindowTests
{
    [Fact]
    public void MainWindowInitializesOnStaThread()
    {
        Exception? initializationError = null;
        var thread = new Thread(() =>
        {
            try
            {
                var application = new App();
                application.InitializeComponent();
                _ = new MainWindow(new AppSettings(), new SettingsService());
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
