using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Floaty.Models;
using Floaty.Services;
using Floaty.Views;
using Floaty.ViewModels;
using PdfiumViewer;
using PdfiumViewer.Core;
using PdfiumViewer.Enums;

namespace Floaty.Tests;

[Collection("WPF UI")]
public sealed class PdfiumTests
{
    [Fact]
    public void FloatingToolbarsMoveBelowCompactWindowControls()
    {
        Exception? layoutError = null;
        var thread = new Thread(() =>
        {
            Window? window = null;
            try
            {
                var viewModel = new MainViewModel(new AppSettings { CompactMode = true });
                var pdfViewer = new PdfViewer();
                var imageViewer = new ImageViewer();
                var host = new Grid();
                var leftMenu = new Border
                {
                    Width = 100,
                    Height = 38,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Background = Brushes.Transparent
                };
                var rightMenu = new Border
                {
                    Width = 100,
                    Height = 38,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Background = Brushes.Transparent
                };
                host.Children.Add(leftMenu);
                host.Children.Add(rightMenu);
                host.Children.Add(pdfViewer);
                host.Children.Add(imageViewer);
                window = new Window
                {
                    Width = 350,
                    Height = 260,
                    DataContext = viewModel,
                    Content = host
                };
                NameScope.SetNameScope(window, new NameScope());
                window.RegisterName("CompactLeftMenu", leftMenu);
                window.RegisterName("CompactRightMenu", rightMenu);
                window.Show();
                window.UpdateLayout();

                var pdfToolbar = pdfViewer.FindName("FloatingToolbar") as Border
                    ?? throw new InvalidOperationException("The PDF floating toolbar was not found.");
                var imageToolbar = imageViewer.FindName("FloatingToolbar") as Border
                    ?? throw new InvalidOperationException("The image floating toolbar was not found.");
                var imageFitButton = imageViewer.FindName("FitButton") as Button
                    ?? throw new InvalidOperationException("The image fit button was not found.");
                if (imageFitButton.Content is not Viewbox)
                    throw new InvalidOperationException("The image fit button should display an icon instead of text.");
                var compactMargin = new Thickness(8, 50, 8, 8);
                if (pdfToolbar.Margin != compactMargin || imageToolbar.Margin != compactMargin)
                    throw new InvalidOperationException("Floating toolbars did not move below the overlapping compact controls.");

                window.Width = 900;
                window.UpdateLayout();
                if (pdfToolbar.Margin != new Thickness(8) || imageToolbar.Margin != new Thickness(8))
                    throw new InvalidOperationException("Floating toolbars did not return to the top when there was enough room.");

                viewModel.CompactMode = false;
                window.UpdateLayout();
                if (pdfToolbar.Margin != new Thickness(8) || imageToolbar.Margin != new Thickness(8))
                    throw new InvalidOperationException("Floating toolbars should stay at the top outside compact mode.");
            }
            catch (Exception exception)
            {
                layoutError = exception;
            }
            finally
            {
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(layoutError);
    }

    [Fact]
    public void PdfVerticalScrollBarStaysAtRightAndCanvasEndsBeforeIt()
    {
        Exception? layoutError = null;
        double scrollViewerWidth = 0;
        double contentPresenterWidth = 0;
        double verticalScrollBarWidth = 0;
        double scrollableWidth = 0;
        Visibility verticalScrollBarVisibilityWithoutOverflow = Visibility.Collapsed;
        ScrollBarVisibility horizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Visibility verticalScrollBarVisibility = Visibility.Collapsed;
        bool hasHorizontalScrollBar = true;

        var thread = new Thread(() =>
        {
            try
            {
                var viewer = new PdfViewer();
                var window = new Window
                {
                    Width = 360,
                    Height = 260,
                    Content = viewer
                };
                window.Show();
                window.UpdateLayout();

                var scrollViewer = FindVisualChildren<ScrollViewer>(viewer)
                    .OrderByDescending(candidate => candidate.ActualWidth)
                    .FirstOrDefault()
                    ?? throw new InvalidOperationException("The PDF viewer has no ScrollViewer.");

                scrollViewer.Content = new Border { Width = 20, Height = 20 };
                window.UpdateLayout();
                scrollViewer.UpdateLayout();
                var verticalScrollBar = scrollViewer.Template.FindName(
                    "PART_VerticalScrollBar",
                    scrollViewer) as ScrollBar
                    ?? throw new InvalidOperationException("The PDF ScrollViewer has no vertical scrollbar.");
                verticalScrollBarVisibilityWithoutOverflow = verticalScrollBar.Visibility;

                scrollViewer.Content = new Border { Width = 1200, Height = 900 };
                window.UpdateLayout();
                scrollViewer.UpdateLayout();

                var contentPresenter = scrollViewer.Template.FindName(
                    "PART_ScrollContentPresenter",
                    scrollViewer) as ScrollContentPresenter
                    ?? throw new InvalidOperationException("The PDF ScrollViewer has no content presenter.");

                scrollViewerWidth = scrollViewer.ActualWidth;
                contentPresenterWidth = contentPresenter.ActualWidth;
                verticalScrollBarWidth = verticalScrollBar.ActualWidth;
                scrollableWidth = scrollViewer.ScrollableWidth;
                horizontalScrollBarVisibility = scrollViewer.HorizontalScrollBarVisibility;
                verticalScrollBarVisibility = verticalScrollBar.Visibility;
                hasHorizontalScrollBar = scrollViewer.Template.FindName(
                    "PART_HorizontalScrollBar",
                    scrollViewer) is not null;
                window.Close();
            }
            catch (Exception exception)
            {
                layoutError = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(layoutError);
        Assert.True(scrollableWidth > 0,
            $"Expected horizontal scrolling to remain available without a horizontal bar.");
        Assert.Equal(ScrollBarVisibility.Hidden, horizontalScrollBarVisibility);
        Assert.False(hasHorizontalScrollBar);
        Assert.Equal(Visibility.Visible, verticalScrollBarVisibilityWithoutOverflow);
        Assert.Equal(Visibility.Visible, verticalScrollBarVisibility);
        Assert.True(verticalScrollBarWidth > 0);
        Assert.InRange(scrollViewerWidth - contentPresenterWidth - verticalScrollBarWidth, -1, 1);
    }

    [Fact]
    public void PdfFitUsesTheSpaceLeftOfTheVerticalScrollbar()
    {
        Exception? layoutError = null;
        double viewerWidth = 0;
        double contentWidth = 0;
        double scaledPageWidth = 0;
        int rendererDpi = 0;
        PdfRenderFlags rendererFlags = PdfRenderFlags.None;
        double dpiScale = 1;
        int renderedPixelWidth = 0;
        double displayedPixelWidth = 0;
        int nextPagePixelWidth = 0;
        double nextPageDisplayedPixelWidth = 0;
        double nextPageResolutionAfterNavigation = 0;
        double previousPageResolutionAfterNavigation = 0;

        var thread = new Thread(() =>
        {
            try
            {
                var viewer = new PdfViewer();
                var window = new Window
                {
                    Width = 360,
                    Height = 260,
                    Content = viewer
                };
                window.Show();
                window.UpdateLayout();

                var renderer = viewer.FindName("Renderer") as PDFViewer
                    ?? throw new InvalidOperationException("The PDF renderer was not found.");
                var stream = new MemoryStream(CreateMultipagePdf(2));
                var document = PdfDocument.Load(stream);
                renderer.Document = document;
                window.UpdateLayout();

                var contentPresenter = FindVisualChildren<ScrollContentPresenter>(renderer)
                    .FirstOrDefault()
                    ?? throw new InvalidOperationException("The PDF viewer has no content presenter.");
                var fitButton = viewer.FindName("FitButton") as Button
                    ?? throw new InvalidOperationException("The PDF fit button was not found.");
                if (fitButton.Content is not Viewbox)
                    throw new InvalidOperationException("The PDF fit button should display an icon instead of text.");
                fitButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, fitButton));
                window.UpdateLayout();

                viewerWidth = renderer.ActualWidth;
                contentWidth = contentPresenter.ActualWidth;
                scaledPageWidth = renderer.Zoom * document.Pages[0].Size.Width;
                rendererDpi = renderer.Dpi;
                rendererFlags = renderer.Flags;
                dpiScale = VisualTreeHelper.GetDpi(renderer).DpiScaleX;
                if (!PumpDispatcherUntil(
                        () => renderer.Items[0] is Image currentPage
                            && currentPage.Source is BitmapSource currentBitmap
                            && currentBitmap.PixelWidth >= currentPage.ActualWidth * dpiScale
                            && renderer.Items[1] is Image nextPage
                            && nextPage.Source is BitmapSource,
                        TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("The visible PDF page did not reach full resolution.");
                }

                var currentPageImage = renderer.Items[0] as Image
                    ?? throw new InvalidOperationException("The first PDF page image was not found.");
                var currentBitmap = currentPageImage.Source as BitmapSource
                    ?? throw new InvalidOperationException("The visible PDF page has no bitmap source.");
                renderedPixelWidth = currentBitmap.PixelWidth;
                displayedPixelWidth = currentPageImage.ActualWidth * dpiScale;
                var nextPageImage = renderer.Items[1] as Image
                    ?? throw new InvalidOperationException("The next PDF page image was not found.");
                var nextPageBitmap = nextPageImage.Source as BitmapSource
                    ?? throw new InvalidOperationException("The next PDF page has not rendered.");
                nextPagePixelWidth = nextPageBitmap.PixelWidth;
                nextPageDisplayedPixelWidth = nextPageImage.ActualWidth * dpiScale;

                var scrollViewer = FindVisualChildren<ScrollViewer>(renderer)
                    .OrderByDescending(candidate => candidate.ActualWidth)
                    .First();
                var nextSectionButton = viewer.FindName("NextSectionButton") as Button
                    ?? throw new InvalidOperationException("The next-section button was not found.");
                var previousSectionButton = viewer.FindName("PreviousSectionButton") as Button
                    ?? throw new InvalidOperationException("The previous-section button was not found.");
                var nextPageButton = viewer.FindName("NextPageButton") as Button
                    ?? throw new InvalidOperationException("The next-page button was not found.");
                var previousPageButton = viewer.FindName("PreviousPageButton") as Button
                    ?? throw new InvalidOperationException("The previous-page button was not found.");
                var pageHeight = scrollViewer.ExtentHeight / renderer.PageCount;
                var overlap = Math.Min(48, scrollViewer.ViewportHeight * 0.08);
                var sectionDistance = scrollViewer.ViewportHeight - overlap;

                nextSectionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, nextSectionButton));
                window.UpdateLayout();
                if (Math.Abs(scrollViewer.VerticalOffset - sectionDistance) > 1)
                    throw new InvalidOperationException("Next-section navigation did not scroll by one overlapping viewport.");
                if (renderer.ItemContainerGenerator.ContainerFromIndex(0) is not FrameworkElement firstPageContainer
                    || firstPageContainer.RenderTransform is not TransformGroup firstPageTransforms
                    || !firstPageTransforms.Children
                        .OfType<TranslateTransform>()
                        .Any(transform => Math.Abs(transform.Y + scrollViewer.VerticalOffset) < 1))
                {
                    throw new InvalidOperationException("The PDF page offset was not applied as a render transform.");
                }

                previousSectionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, previousSectionButton));
                window.UpdateLayout();
                if (Math.Abs(scrollViewer.VerticalOffset) > 1)
                    throw new InvalidOperationException("Previous-section navigation did not restore the previous viewport.");

                nextPageButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, nextPageButton));
                window.UpdateLayout();
                if (Math.Abs(scrollViewer.VerticalOffset - pageHeight) > 1)
                    throw new InvalidOperationException("Next-page navigation did not jump to the page start.");

                previousPageButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, previousPageButton));
                window.UpdateLayout();
                if (Math.Abs(scrollViewer.VerticalOffset) > 1)
                    throw new InvalidOperationException("Previous-page navigation did not jump to the page start.");

                scrollViewer.ScrollToVerticalOffset(scrollViewer.ScrollableHeight);
                window.UpdateLayout();
                if (!PumpDispatcherUntil(
                        () => renderer.Items[1] is Image visiblePage
                            && visiblePage.Source is BitmapSource visibleBitmap
                            && visibleBitmap.PixelWidth >= visiblePage.ActualWidth * dpiScale,
                        TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("The newly visible PDF page did not reach full resolution.");
                }

                nextPageResolutionAfterNavigation =
                    ((BitmapSource)nextPageImage.Source!).PixelWidth / nextPageImage.ActualWidth;
                previousPageResolutionAfterNavigation =
                    currentPageImage.Source is BitmapSource previousPageBitmap
                        ? previousPageBitmap.PixelWidth / currentPageImage.ActualWidth
                        : 0;
                window.Close();
                stream.Dispose();
            }
            catch (Exception exception)
            {
                layoutError = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(layoutError);
        Assert.True(viewerWidth > contentWidth);
        Assert.InRange(scaledPageWidth + 12 - contentWidth, -1, 1);
        Assert.Equal(54, rendererDpi);
        Assert.True((rendererFlags & PdfRenderFlags.CorrectFromDpi) != 0);
        Assert.True(renderedPixelWidth + 1 >= displayedPixelWidth,
            $"Expected at least {displayedPixelWidth} render pixels, got {renderedPixelWidth}.");
        Assert.True(nextPagePixelWidth + 1 >= nextPageDisplayedPixelWidth,
            $"Expected the adjacent offscreen page to reach full resolution, got {nextPagePixelWidth} pixels.");
        Assert.True(nextPageResolutionAfterNavigation >= dpiScale - 0.01);
        Assert.True(previousPageResolutionAfterNavigation >= dpiScale - 0.01);
    }

    [Fact]
    public void PdfViewerRestoresTheSavedPageWhenLoadingATab()
    {
        Exception? loadError = null;
        int restoredPageIndex = -1;
        int savedPageIndexAfterScroll = -1;
        double restoredScrollPageCoordinate = 0;
        double savedScrollPageCoordinateAfterScroll = 0;
        string? displayedPageNumber = null;
        var root = Path.Combine(Path.GetTempPath(), $"FloatyPdfRestore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "multipage.pdf");
        File.WriteAllBytes(path, CreateMultipagePdf(8));

        var thread = new Thread(() =>
        {
            Window? window = null;
            PDFViewer? renderer = null;
            try
            {
                var tab = new ViewerTabViewModel(path, DocumentKind.Pdf, 4, 4.65);
                var viewer = new PdfViewer { DataContext = tab };
                window = new Window
                {
                    Width = 360,
                    Height = 260,
                    Content = viewer
                };
                window.Show();
                window.UpdateLayout();

                renderer = viewer.FindName("Renderer") as PDFViewer
                    ?? throw new InvalidOperationException("The PDF renderer was not found.");
                var pageNumber = viewer.FindName("PageNumber") as TextBox
                    ?? throw new InvalidOperationException("The PDF page number field was not found.");
                var scrollViewer = FindVisualChildren<ScrollViewer>(renderer)
                    .OrderByDescending(candidate => candidate.ActualWidth)
                    .First();
                if (!PumpDispatcherUntil(
                        () => renderer.PageCount == 8
                            && scrollViewer.ExtentHeight > 0
                            && Math.Abs(
                                scrollViewer.VerticalOffset
                                    / (scrollViewer.ExtentHeight / renderer.PageCount)
                                - 4.65) < 0.01,
                        TimeSpan.FromSeconds(10)))
                {
                    throw new TimeoutException(
                        $"Expected to restore scroll position 4.65, but got "
                        + $"{scrollViewer.VerticalOffset / (scrollViewer.ExtentHeight / renderer.PageCount)}.");
                }

                restoredPageIndex = tab.LastPdfPageIndex;
                displayedPageNumber = pageNumber.Text;
                restoredScrollPageCoordinate = scrollViewer.VerticalOffset
                    / (scrollViewer.ExtentHeight / renderer.PageCount);
                var pageHeight = scrollViewer.ExtentHeight / renderer.PageCount;
                scrollViewer.ScrollToVerticalOffset(pageHeight * 6);
                if (!PumpDispatcherUntil(
                        () => pageNumber.Text == "7" && tab.LastPdfPageIndex == 6,
                        TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("Scrolling did not update the tab's saved page.");
                }

                savedPageIndexAfterScroll = tab.LastPdfPageIndex;
                savedScrollPageCoordinateAfterScroll = tab.LastPdfScrollPosition ?? -1;
            }
            catch (Exception exception)
            {
                loadError = exception;
            }
            finally
            {
                if (renderer?.Document is not null)
                    renderer.Document = null;
                window?.Close();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Directory.Delete(root, recursive: true);

        Assert.Null(loadError);
        Assert.Equal(4, restoredPageIndex);
        Assert.Equal("5", displayedPageNumber);
        Assert.Equal(6, savedPageIndexAfterScroll);
        Assert.InRange(restoredScrollPageCoordinate, 4.64, 4.66);
        Assert.InRange(savedScrollPageCoordinateAfterScroll, 5.99, 6.01);
    }

    [Fact]
    public void PdfPanelDoesNotRemeasureForSmallScrollOffsets()
    {
        Exception? layoutError = null;
        bool measureStayedValid = false;
        bool arrangeStayedValid = false;

        var thread = new Thread(() =>
        {
            try
            {
                var viewer = new PdfViewer();
                var window = new Window
                {
                    Width = 360,
                    Height = 260,
                    Content = viewer
                };
                window.Show();
                window.UpdateLayout();

                var renderer = viewer.FindName("Renderer") as PDFViewer
                    ?? throw new InvalidOperationException("The PDF renderer was not found.");
                using var stream = new MemoryStream(CreateMultipagePdf(8));
                using var document = PdfDocument.Load(stream);
                renderer.Document = document;
                window.UpdateLayout();

                var panel = FindVisualChildren<VirtualizingPdfPanel>(renderer)
                    .FirstOrDefault()
                    ?? throw new InvalidOperationException("The virtualizing PDF panel was not found.");
                panel.SetVerticalOffset(1);
                measureStayedValid = panel.IsMeasureValid;
                arrangeStayedValid = panel.IsArrangeValid;
                window.Close();
            }
            catch (Exception exception)
            {
                layoutError = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(layoutError);
        Assert.True(measureStayedValid);
        Assert.True(arrangeStayedValid);
    }

    [Fact]
    public void PdfiumLoadsTextAndRendersPage()
    {
        using var stream = new MemoryStream(CreatePdf("Floaty test document"));
        using var document = PdfDocument.Load(stream);

        Assert.Equal(1, document.PageCount);
        Assert.Contains("Floaty test document", document.Pages[0].GetText());

        using var rendered = document.Pages[0].Render(
            300,
            400,
            96,
            96,
            PdfRotation.Rotate0,
            PdfRenderFlags.None);
        using var imageStream = new MemoryStream();
        rendered.Save(imageStream, ImageFormat.Png);
        Assert.True(imageStream.Length > 0);
    }

    [Fact]
    public void PdfiumLoadsDocumentsWith250Pages()
    {
        using var stream = new MemoryStream(CreateMultipagePdf(250));
        using var document = PdfDocument.Load(stream);

        Assert.Equal(250, document.PageCount);
        Assert.True(document.Pages[249].Size.Width > 0);
    }

    internal static void VerifyPdfViewerRendersVisiblePageOf250PageDocument()
    {
        Exception? renderError = null;
        Window? window = null;
        try
        {
            var viewer = new PdfViewer();
            window = new Window { Width = 360, Height = 260, Content = viewer };
            window.Show();
            window.UpdateLayout();

            var renderer = viewer.FindName("Renderer") as PDFViewer
                ?? throw new InvalidOperationException("The PDF renderer was not found.");
            using var stream = new MemoryStream(CreateMultipagePdf(250));
            using var document = PdfDocument.Load(stream);
            renderer.Document = document;
            window.UpdateLayout();

            if (!PumpDispatcherUntil(
                    () => FindVisualChildren<Image>(renderer).Any(image => image.Source is not null),
                    TimeSpan.FromSeconds(5)))
            {
                var scrollViewer = FindVisualChildren<ScrollViewer>(renderer).FirstOrDefault();
                throw new TimeoutException(
                    $"No visible page rendered: pages={renderer.PageCount}, items={renderer.Items.Count}, "
                    + $"range={renderer.RenderRange.RenderStartIndex}-{renderer.RenderRange.RenderEndIndex}, "
                    + $"images={FindVisualChildren<Image>(renderer).Count()}, "
                    + $"extent={scrollViewer?.ExtentHeight}, viewport={scrollViewer?.ViewportHeight}.");
            }

            var firstPageContainer = renderer.ItemContainerGenerator.ContainerFromIndex(0) as DependencyObject
                ?? throw new InvalidOperationException("The first PDF page container was not realized.");
            var firstPageImage = FindVisualChildren<Image>(firstPageContainer)
                .First(image => image.Source is not null);
            var oldPageSource = firstPageImage.Source;
            var zoomInButton = FindVisualChildren<Button>(viewer)
                .First(button => Equals(button.Content, "+"));
            zoomInButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, zoomInButton));
            var expectedZoom = renderer.Zoom;
            var expectedPageWidth = document.Pages[0].Size.Width * expectedZoom;
            if (Math.Abs(firstPageImage.Width - expectedPageWidth) > 0.1)
                throw new InvalidOperationException("The visible PDF page retained its pre-zoom width.");

            if (!PumpDispatcherUntil(
                    () => !ReferenceEquals(firstPageImage.Source, oldPageSource),
                    TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException("The zoomed PDF page did not finish rendering.");
            }

            var primaryScrollViewer = FindVisualChildren<ScrollViewer>(renderer)
                .OrderByDescending(candidate => candidate.ActualWidth)
                .First();
            var pageNumber = viewer.FindName("PageNumber") as TextBox
                ?? throw new InvalidOperationException("The PDF page number field was not found.");
            var pageHeight = primaryScrollViewer.ExtentHeight / renderer.PageCount;
            bool IsPageRendered(int index) =>
                renderer.ItemContainerGenerator.ContainerFromIndex(index) is DependencyObject container
                && FindVisualChildren<Image>(container).Any(image => image.Source is not null);

            primaryScrollViewer.ScrollToVerticalOffset(pageHeight * 124);
            window.UpdateLayout();
            if (!PumpDispatcherUntil(
                    () => pageNumber.Text == "125" && IsPageRendered(124),
                    TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException(
                    $"A middle PDF page did not render: current page={pageNumber.Text}, "
                    + $"range={renderer.RenderRange.RenderStartIndex}-{renderer.RenderRange.RenderEndIndex}.");
            }

            primaryScrollViewer.ScrollToVerticalOffset(primaryScrollViewer.ScrollableHeight);
            window.UpdateLayout();
            if (!PumpDispatcherUntil(
                    () => pageNumber.Text == renderer.PageCount.ToString()
                        && IsPageRendered(renderer.PageCount - 1),
                    TimeSpan.FromSeconds(5)))
            {
                var realizedPages = FindVisualChildren<PDFViewerItemContainer>(renderer)
                    .Select(container => renderer.ItemContainerGenerator.IndexFromContainer(container))
                    .OrderBy(index => index);
                throw new TimeoutException(
                    $"The last PDF page did not render: current page={pageNumber.Text}, "
                    + $"offset={primaryScrollViewer.VerticalOffset}, "
                    + $"extent={primaryScrollViewer.ExtentHeight}, "
                    + $"viewport={primaryScrollViewer.ViewportHeight}, "
                    + $"range={renderer.RenderRange.RenderStartIndex}-{renderer.RenderRange.RenderEndIndex}, "
                    + $"realized={string.Join(",", realizedPages)}.");
            }

            var realizedContainers = FindVisualChildren<PDFViewerItemContainer>(renderer).Count();
            if (realizedContainers >= renderer.PageCount)
                throw new InvalidOperationException("The viewer realized every page container.");
        }
        catch (Exception exception)
        {
            renderError = exception;
        }
        finally
        {
            window?.Close();
        }

        Assert.Null(renderError);
    }

    private static byte[] CreatePdf(string text)
    {
        var contentStream = $"BT /F1 18 Tf 72 720 Td ({text}) Tj ET\n";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(contentStream)} >>\nstream\n{contentStream}endstream"
        };

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        foreach (var (body, index) in objects.Select((body, index) => (body, index)))
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{index + 1} 0 obj\n{body}\nendobj\n");
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1))
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static byte[] CreateMultipagePdf(int pageCount)
    {
        var pageReferences = string.Join(" ", Enumerable.Range(3, pageCount).Select(id => $"{id} 0 R"));
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{pageReferences}] /Count {pageCount} >>"
        };
        objects.AddRange(Enumerable.Repeat(
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>",
            pageCount));

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        foreach (var (body, index) in objects.Select((body, index) => (body, index)))
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{index + 1} 0 obj\n{body}\nendobj\n");
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1))
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static bool PumpDispatcherUntil(Func<bool> condition, TimeSpan timeout)
    {
        if (condition())
            return true;

        var frame = new DispatcherFrame();
        var started = DateTime.UtcNow;
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(10)
        };
        timer.Tick += (_, _) =>
        {
            if (!condition() && DateTime.UtcNow - started < timeout)
                return;

            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
        return condition();
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
        where T : DependencyObject
    {
        if (root is T match)
            yield return match;

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (var child in FindVisualChildren<T>(VisualTreeHelper.GetChild(root, index)))
                yield return child;
        }
    }
}
