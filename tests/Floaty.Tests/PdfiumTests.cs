using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Floaty.Views;
using PdfiumViewer;
using PdfiumViewer.Core;
using PdfiumViewer.Enums;

namespace Floaty.Tests;

[Collection("WPF UI")]
public sealed class PdfiumTests
{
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
                var stream = new MemoryStream(CreatePdf("Fit width test"));
                var document = PdfDocument.Load(stream);
                renderer.Document = document;
                window.UpdateLayout();

                var contentPresenter = FindVisualChildren<ScrollContentPresenter>(renderer)
                    .FirstOrDefault()
                    ?? throw new InvalidOperationException("The PDF viewer has no content presenter.");
                var fitButton = FindVisualChildren<Button>(viewer)
                    .FirstOrDefault(button => Equals(button.Content, "Fit"))
                    ?? throw new InvalidOperationException("The PDF fit button was not found.");
                fitButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, fitButton));
                window.UpdateLayout();

                viewerWidth = renderer.ActualWidth;
                contentWidth = contentPresenter.ActualWidth;
                scaledPageWidth = renderer.Zoom * document.Pages[0].Size.Width;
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
        Assert.InRange(scaledPageWidth - contentWidth, -1, 1);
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
