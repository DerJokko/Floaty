using System.IO;

namespace Floaty.Services;

public enum DocumentKind
{
    Image,
    Pdf
}

public static class FileService
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp"
    };

    public static bool TryGetKind(string path, out DocumentKind kind)
    {
        var extension = Path.GetExtension(path);
        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            kind = DocumentKind.Pdf;
            return true;
        }

        if (ImageExtensions.Contains(extension))
        {
            kind = DocumentKind.Image;
            return true;
        }

        kind = default;
        return false;
    }

    public static IEnumerable<string> ExpandPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    if (TryGetKind(file, out _))
                        yield return file;
                }
            }
            else if (TryGetKind(path, out _))
            {
                yield return path;
            }
        }
    }
}
