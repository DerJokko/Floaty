using System.IO;
using Floaty.Services;

namespace Floaty.Tests;

public sealed class FileServiceTests
{
    [Theory]
    [InlineData(".jpg", DocumentKind.Image)]
    [InlineData(".WEBP", DocumentKind.Image)]
    [InlineData(".tiff", DocumentKind.Image)]
    [InlineData(".PDF", DocumentKind.Pdf)]
    public void TryGetKindRecognizesSupportedExtensions(string extension, DocumentKind expected)
    {
        Assert.True(FileService.TryGetKind($"sample{extension}", out var kind));
        Assert.Equal(expected, kind);
    }

    [Fact]
    public void TryGetKindRejectsUnsupportedExtensions()
    {
        Assert.False(FileService.TryGetKind("sample.txt", out _));
    }

    [Fact]
    public void ExpandPathsRecursesAndFiltersUnsupportedFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatyTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "nested"));
        try
        {
            File.WriteAllText(Path.Combine(root, "image.PNG"), "image");
            File.WriteAllText(Path.Combine(root, "notes.txt"), "text");
            File.WriteAllText(Path.Combine(root, "nested", "document.pdf"), "pdf");

            var files = FileService.ExpandPaths([root]).ToArray();

            Assert.Equal(2, files.Length);
            Assert.Contains(files, path => path.EndsWith("image.PNG", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(files, path => path.EndsWith("document.pdf", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(files, path => path.EndsWith("notes.txt", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
