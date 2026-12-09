using System.IO;
using Floaty.Models;
using Floaty.Services;

namespace Floaty.Tests;

public sealed class SettingsServiceTests
{
    [Fact]
    public void SaveAndLoadRetainsWindowAndStartupSettings()
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatySettingsTests-{Guid.NewGuid():N}");
        var path = Path.Combine(root, "settings.json");
        try
        {
            var settings = new AppSettings
            {
                WindowWidth = 940,
                WindowHeight = 620,
                WindowLeft = 120,
                WindowTop = 90,
                AlwaysOnTop = false,
                DarkMode = false,
                ReopenLastFiles = true,
                TouchResizeBorder = true,
                ShowCornerMoveHandles = true,
                LastFiles = ["first.png", "second.pdf"]
            };
            var service = new SettingsService(path);

            service.Save(settings);
            var loaded = service.Load();

            Assert.Equal(settings.WindowWidth, loaded.WindowWidth);
            Assert.Equal(settings.WindowHeight, loaded.WindowHeight);
            Assert.Equal(settings.WindowLeft, loaded.WindowLeft);
            Assert.Equal(settings.WindowTop, loaded.WindowTop);
            Assert.Equal(settings.AlwaysOnTop, loaded.AlwaysOnTop);
            Assert.Equal(settings.DarkMode, loaded.DarkMode);
            Assert.Equal(settings.ReopenLastFiles, loaded.ReopenLastFiles);
            Assert.Equal(settings.TouchResizeBorder, loaded.TouchResizeBorder);
            Assert.Equal(settings.ShowCornerMoveHandles, loaded.ShowCornerMoveHandles);
            Assert.Equal(settings.LastFiles, loaded.LastFiles);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
