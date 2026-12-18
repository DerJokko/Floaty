using System.IO;
using Floaty.Models;
using Floaty.Services;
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
    public async Task OpenFilesKeepsOnlyTheTenMostRecentUniquePaths()
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatyRecentFiles-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var paths = Enumerable.Range(1, 12)
            .Select(index => Path.Combine(root, $"document-{index}.pdf"))
            .ToArray();
        try
        {
            foreach (var path in paths)
                File.WriteAllText(path, "%PDF-1.4");

            var settings = new AppSettings();
            var viewModel = new MainViewModel(settings);
            await viewModel.OpenFilesAsync(paths);

            Assert.Equal(
                paths.Reverse().Take(10).Select(Path.GetFullPath),
                settings.RecentFiles);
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

    [Fact]
    public void ClosingSelectedTabReturnsToTheMostRecentlySelectedTab()
    {
        var viewModel = new MainViewModel(new AppSettings());
        var first = new ViewerTabViewModel("first.pdf", DocumentKind.Pdf);
        var second = new ViewerTabViewModel("second.png", DocumentKind.Image);
        var third = new ViewerTabViewModel("third.pdf", DocumentKind.Pdf);
        viewModel.Tabs.Add(first);
        viewModel.Tabs.Add(second);
        viewModel.Tabs.Add(third);
        viewModel.SelectedTab = first;
        viewModel.SelectedTab = second;
        viewModel.SelectedTab = third;
        viewModel.SelectedTab = first;

        viewModel.CloseTab(first);

        Assert.Same(third, viewModel.SelectedTab);
    }

    [Fact]
    public void ClosingPdfTabPersistsItsLastPageForItsFullPath()
    {
        var path = Path.Combine(Path.GetTempPath(), $"FloatyRemembered-{Guid.NewGuid():N}.pdf");
        var settings = new AppSettings { RememberPdfPages = true };
        var viewModel = new MainViewModel(settings);
        var tab = new ViewerTabViewModel(path, DocumentKind.Pdf, 7, 7.65);
        viewModel.Tabs.Add(tab);

        viewModel.CloseTab(tab);

        Assert.Equal(7, settings.PdfPagePositions[Path.GetFullPath(path)]);
        Assert.Equal(7.65, settings.PdfScrollPositions[Path.GetFullPath(path)]);
    }

    [Fact]
    public async Task OpenFilesRestoresRememberedPdfPageOnlyWhenEnabled()
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatyPdfPages-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var pdfPath = Path.Combine(root, "document.pdf");
        File.WriteAllText(pdfPath, "%PDF-1.4");
        try
        {
            var settings = new AppSettings
            {
                RememberPdfPages = true,
                PdfPagePositions = new Dictionary<string, int>
                {
                    [Path.GetFullPath(pdfPath)] = 6
                },
                PdfScrollPositions = new Dictionary<string, double>
                {
                    [Path.GetFullPath(pdfPath)] = 6.75
                }
            };
            var viewModel = new MainViewModel(settings);
            await viewModel.OpenFilesAsync([pdfPath]);

            Assert.Equal(6, Assert.Single(viewModel.Tabs).LastPdfPageIndex);
            Assert.Equal(6.75, viewModel.Tabs[0].LastPdfScrollPosition);

            viewModel.SetRememberPdfPages(false);
            Assert.Empty(settings.PdfPagePositions);
            Assert.Empty(settings.PdfScrollPositions);

            var disabledSettings = new AppSettings
            {
                PdfPagePositions = new Dictionary<string, int>
                {
                    [Path.GetFullPath(pdfPath)] = 6
                },
                PdfScrollPositions = new Dictionary<string, double>
                {
                    [Path.GetFullPath(pdfPath)] = 6.75
                }
            };
            var disabledViewModel = new MainViewModel(disabledSettings);
            await disabledViewModel.OpenFilesAsync([pdfPath]);

            Assert.Equal(0, Assert.Single(disabledViewModel.Tabs).LastPdfPageIndex);
            Assert.Null(disabledViewModel.Tabs[0].LastPdfScrollPosition);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
