using System.IO;
using Floaty.Models;
using Floaty.ViewModels;
using SkiaSharp;

namespace Floaty.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task OpenFilesCreatesImageAndPdfTabsAndSelectsTheLastFile()
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatyTabs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var imagePath = Path.Combine(root, "preview.png");
        var pdfPath = Path.Combine(root, "document.pdf");
        try
        {
            using (var bitmap = new SKBitmap(2, 2))
            using (var image = SKImage.FromBitmap(bitmap))
            using (var encoded = image.Encode(SKEncodedImageFormat.Png, 100))
                File.WriteAllBytes(imagePath, encoded!.ToArray());
            File.WriteAllText(pdfPath, "%PDF-1.4");

            var viewModel = new MainViewModel(new AppSettings());
            await viewModel.OpenFilesAsync([imagePath, pdfPath]);

            Assert.Equal(2, viewModel.Tabs.Count);
            Assert.True(viewModel.Tabs[0].IsImage);
            Assert.Equal("PNG", viewModel.Tabs[0].FileTypeTitle);
            Assert.Equal(2, viewModel.Tabs[0].Image!.PixelWidth);
            Assert.True(viewModel.Tabs[1].IsPdf);
            Assert.Equal(Path.GetFullPath(pdfPath), viewModel.SelectedTab!.Path);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task OpenFilesReportsMissingAndUnsupportedInputs()
    {
        var viewModel = new MainViewModel(new AppSettings());
        string? error = null;
        viewModel.ErrorOccurred += message => error = message;
        var missingImage = Path.Combine(Path.GetTempPath(), $"FloatyMissing-{Guid.NewGuid():N}.png");
        var unsupportedFile = Path.Combine(Path.GetTempPath(), $"FloatyUnsupported-{Guid.NewGuid():N}.txt");
        File.WriteAllText(unsupportedFile, "unsupported");
        try
        {
            await viewModel.OpenFilesAsync([missingImage, unsupportedFile]);

            Assert.Empty(viewModel.Tabs);
            Assert.Contains("nicht gefunden", error);
            Assert.Contains("nicht unterstützt", error);
        }
        finally
        {
            File.Delete(unsupportedFile);
        }
    }
}
