namespace Floaty.Models;

public sealed class AppSettings
{
    public double WindowWidth { get; set; } = 720;
    public double WindowHeight { get; set; } = 520;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool AlwaysOnTop { get; set; } = true;
    public bool DarkMode { get; set; } = true;
    public bool CompactMode { get; set; }
    public bool ReopenLastFiles { get; set; }
    public bool RememberPdfPages { get; set; }
    public bool TouchResizeBorder { get; set; }
    public bool ShowCornerMoveHandles { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    public string? SkippedUpdateTag { get; set; }
    public DateTime? UpdateSnoozedOn { get; set; }
    public string Language { get; set; } = "de";
    public string ZoomMode { get; set; } = "Fit";
    public List<string> LastFiles { get; set; } = [];
    public List<string> RecentFiles { get; set; } = [];
    public Dictionary<string, int> PdfPagePositions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, double> PdfScrollPositions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
