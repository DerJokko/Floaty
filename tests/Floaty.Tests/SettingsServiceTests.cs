using System.IO;
using Floaty.Models;
using Floaty.Services;

namespace Floaty.Tests;

public sealed class SettingsServiceTests
{
    [Fact]
    public void LoadSeedsRecentFilesFromPreviouslySavedOpenTabs()
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatyRecentMigration-{Guid.NewGuid():N}");
        var path = Path.Combine(root, "settings.json");
        try
        {
            var service = new SettingsService(path);
            service.Save(new AppSettings { LastFiles = ["first.pdf", "second.pdf"] });

            var loaded = service.Load();

            Assert.Equal(["second.pdf", "first.pdf"], loaded.RecentFiles);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LoadDefaultsUpdateChecksToEnabledForExistingSettingsFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatyUpdateSettingsMigration-{Guid.NewGuid():N}");
        var path = Path.Combine(root, "settings.json");
        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(path, """{"LastFiles":[]}""");

            var loaded = new SettingsService(path).Load();

            Assert.True(loaded.CheckForUpdates);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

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
                CompactMode = true,
                Language = "en",
                ReopenLastFiles = true,
                RememberPdfPages = true,
                TouchResizeBorder = true,
                ShowCornerMoveHandles = true,
                CheckForUpdates = false,
                SkippedUpdateTag = "v1.3.0",
                UpdateSnoozedOn = new DateTime(2026, 12, 18),
                LastFiles = ["first.png", "second.pdf"],
                RecentFiles = ["C:\\docs\\first.pdf", "C:\\docs\\second.png"],
                PdfPagePositions = new Dictionary<string, int>
                {
                    ["C:\\docs\\first.pdf"] = 2,
                    ["C:\\docs\\second.pdf"] = 8
                },
                PdfScrollPositions = new Dictionary<string, double>
                {
                    ["C:\\docs\\first.pdf"] = 2.45,
                    ["C:\\docs\\second.pdf"] = 8.9
                }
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
            Assert.Equal(settings.CompactMode, loaded.CompactMode);
            Assert.Equal(settings.Language, loaded.Language);
            Assert.Equal(settings.ReopenLastFiles, loaded.ReopenLastFiles);
            Assert.Equal(settings.RememberPdfPages, loaded.RememberPdfPages);
            Assert.Equal(settings.TouchResizeBorder, loaded.TouchResizeBorder);
            Assert.Equal(settings.ShowCornerMoveHandles, loaded.ShowCornerMoveHandles);
            Assert.Equal(settings.CheckForUpdates, loaded.CheckForUpdates);
            Assert.Equal(settings.SkippedUpdateTag, loaded.SkippedUpdateTag);
            Assert.Equal(settings.UpdateSnoozedOn, loaded.UpdateSnoozedOn);
            Assert.Equal(settings.LastFiles, loaded.LastFiles);
            Assert.Equal(settings.RecentFiles, loaded.RecentFiles);
            Assert.Equal(settings.PdfPagePositions, loaded.PdfPagePositions);
            Assert.Equal(settings.PdfScrollPositions, loaded.PdfScrollPositions);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
