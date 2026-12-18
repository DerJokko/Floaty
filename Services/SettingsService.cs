using System.IO;
using System.Text.Json;
using Floaty.Models;

namespace Floaty.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;

    public SettingsService()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Floaty",
            "settings.json"))
    {
    }

    public SettingsService(string settingsPath)
    {
        _settingsPath = settingsPath;
    }

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
            return new AppSettings();

        var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath), JsonOptions)
            ?? throw new InvalidDataException(LocalizationService.GetString("Error_InvalidSettings"));

        if (!double.IsFinite(settings.WindowWidth) || settings.WindowWidth < 360)
            settings.WindowWidth = 720;
        if (!double.IsFinite(settings.WindowHeight) || settings.WindowHeight < 260)
            settings.WindowHeight = 520;
        if (settings.LastFiles is null)
            settings.LastFiles = [];
        var recentFiles = settings.RecentFiles is { Count: > 0 }
            ? settings.RecentFiles
            : settings.LastFiles.AsEnumerable().Reverse();
        settings.RecentFiles = recentFiles
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();
        settings.PdfPagePositions = settings.PdfPagePositions is null
            ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, int>(settings.PdfPagePositions, StringComparer.OrdinalIgnoreCase);
        settings.PdfScrollPositions = settings.PdfScrollPositions is null
            ? new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, double>(settings.PdfScrollPositions, StringComparer.OrdinalIgnoreCase);
        foreach (var path in settings.PdfPagePositions
            .Where(entry => string.IsNullOrWhiteSpace(entry.Key) || entry.Value < 0)
            .Select(entry => entry.Key)
            .ToArray())
        {
            settings.PdfPagePositions.Remove(path);
        }
        foreach (var path in settings.PdfScrollPositions
            .Where(entry => string.IsNullOrWhiteSpace(entry.Key)
                || !double.IsFinite(entry.Value)
                || entry.Value < 0)
            .Select(entry => entry.Key)
            .ToArray())
        {
            settings.PdfScrollPositions.Remove(path);
        }

        return settings;
    }

    public void Save(AppSettings settings)
    {
        var directory = Path.GetDirectoryName(_settingsPath)
            ?? throw new InvalidOperationException(LocalizationService.GetString("Error_InvalidSettingsPath"));
        Directory.CreateDirectory(directory);

        var temporaryPath = _settingsPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temporaryPath, _settingsPath, overwrite: true);
    }
}
