using System.ComponentModel;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floaty.Services;
using Floaty.ViewModels;
using PdfiumViewer;
using PdfiumViewer.Core;
using PdfiumViewer.Enums;
using WpfImage = System.Windows.Controls.Image;

namespace Floaty.Views;

public partial class PdfViewer : UserControl, IRegionCropProvider
{
    private const double ZoomStep = 1.1;
    private CancellationTokenSource? _loadCancellation;
    private readonly HashSet<ScrollViewer> _scrollViewers = [];
    private bool _fitToWidth;

    public PdfViewer()
    {
        InitializeComponent();
        DependencyPropertyDescriptor
            .FromProperty(PDFViewer.PageProperty, typeof(PDFViewer))
            ?.AddValueChanged(Renderer, (_, _) => UpdatePageLabel());
    }

    public void CopyText()
    {
        if (Renderer.Document is null)
            return;

        var text = Renderer.Document.GetSelectionText();
        if (string.IsNullOrWhiteSpace(text) && Renderer.PageCount > 0)
            text = Renderer.Document.Pages[Math.Clamp(Renderer.Page, 0, Renderer.PageCount - 1)].GetText();
        ClipboardService.CopyText(text);
    }

    public BitmapSource? CreateCrop(Rect selection, FrameworkElement coordinateRoot)
    {
        if (Renderer.Document is null || Renderer.PageCount == 0)
            return null;

        var pageIndex = Math.Clamp(Renderer.Page, 0, Renderer.PageCount - 1);
        var container = Renderer.ItemContainerGenerator.ContainerFromIndex(pageIndex) as DependencyObject;
        var pageImage = container is null ? null : FindPageImage(container);
        if (pageImage is null || pageImage.ActualWidth <= 0 || pageImage.ActualHeight <= 0)
            return null;

        var transform = pageImage.TransformToAncestor(coordinateRoot).Inverse;
        if (transform is null)
            return null;

        var first = transform.Transform(new Point(selection.Left, selection.Top));
        var last = transform.Transform(new Point(selection.Right, selection.Bottom));
        var selected = new Rect(first, last);
        selected.Intersect(new Rect(0, 0, pageImage.ActualWidth, pageImage.ActualHeight));
        if (selected.IsEmpty || selected.Width < 1 || selected.Height < 1)
            return null;

        var page = Renderer.Document.Pages[pageIndex];
        var pageSize = page.Size;
        var maxPoints = Math.Max(pageSize.Width, pageSize.Height);
        var dpi = Math.Min(300f, maxPoints > 0 ? 12000f * 72f / (float)maxPoints : 300f);
        var outputWidth = Math.Max(1, (int)Math.Ceiling(pageSize.Width * dpi / 72));
        var outputHeight = Math.Max(1, (int)Math.Ceiling(pageSize.Height * dpi / 72));
        using var rendered = page.Render(outputWidth, outputHeight, dpi, dpi, PdfRotation.Rotate0, PdfRenderFlags.None);
        using var stream = new MemoryStream();
        rendered.Save(stream, ImageFormat.Png);
        stream.Position = 0;

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();

        var scaleX = bitmap.PixelWidth / pageImage.ActualWidth;
        var scaleY = bitmap.PixelHeight / pageImage.ActualHeight;
        var left = Math.Clamp((int)Math.Floor(selected.Left * scaleX), 0, bitmap.PixelWidth - 1);
        var top = Math.Clamp((int)Math.Floor(selected.Top * scaleY), 0, bitmap.PixelHeight - 1);
        var right = Math.Clamp((int)Math.Ceiling(selected.Right * scaleX), left + 1, bitmap.PixelWidth);
        var bottom = Math.Clamp((int)Math.Ceiling(selected.Bottom * scaleY), top + 1, bitmap.PixelHeight);
        var crop = new CroppedBitmap(bitmap, new Int32Rect(left, top, right - left, bottom - top));
        crop.Freeze();
        return crop;
    }

    private async void Viewer_Loaded(object sender, RoutedEventArgs e)
    {
        AttachScrollHandlers();
        if (DataContext is not ViewerTabViewModel { IsPdf: true } tab || Renderer.Document is not null)
            return;

        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _loadCancellation = new CancellationTokenSource();
        var cancellation = _loadCancellation;
        try
        {
            var document = await Task.Run(() => PdfDocument.Load(tab.Path), cancellation.Token);
            if (cancellation.IsCancellationRequested || !IsLoaded)
            {
                document.Dispose();
                return;
            }

            Renderer.Document = document;
            AttachScrollHandlers();
            FitToAvailableWidth();
            UpdatePageLabel();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            ErrorLabel.Text = $"PDF konnte nicht geöffnet werden:\n{exception.Message}";
            ErrorLabel.Visibility = Visibility.Visible;
        }
    }

    private void Viewer_Unloaded(object sender, RoutedEventArgs e)
    {
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _loadCancellation = null;
        Renderer.Document = null;
        ErrorLabel.Visibility = Visibility.Collapsed;
    }

    private void UpdatePageLabel()
    {
        if (Renderer.PageCount == 0)
            return;

        PageNumber.Text = (Renderer.Page + 1).ToString();
        PageCountLabel.Text = $"/ {Renderer.PageCount}";
    }

    private void PreviousPage_Click(object sender, RoutedEventArgs e) =>
        Renderer.Page = Math.Max(0, Renderer.Page - 1);

    private void NextPage_Click(object sender, RoutedEventArgs e) =>
        Renderer.Page = Math.Min(Renderer.PageCount - 1, Renderer.Page + 1);

    private void ZoomIn_Click(object sender, RoutedEventArgs e)
    {
        _fitToWidth = false;
        var zoom = Renderer.Zoom;
        Renderer.FitWidth = false;
        Renderer.Zoom = Math.Min(zoom * ZoomStep, Renderer.ZoomMax);
    }

    private void ZoomOut_Click(object sender, RoutedEventArgs e)
    {
        _fitToWidth = false;
        var zoom = Renderer.Zoom;
        Renderer.FitWidth = false;
        Renderer.Zoom = Math.Max(zoom / ZoomStep, Renderer.ZoomMin);
    }

    private void Fit_Click(object sender, RoutedEventArgs e)
    {
        _fitToWidth = true;
        AttachScrollHandlers();
        FitToAvailableWidth();
    }

    private void FitToAvailableWidth()
    {
        if (!_fitToWidth || Renderer.Document is null || Renderer.PageCount == 0)
            return;

        var availableWidth = 0d;
        foreach (var scrollViewer in _scrollViewers)
        {
            if (scrollViewer.Template.FindName("PART_ScrollContentPresenter", scrollViewer)
                is ScrollContentPresenter presenter)
            {
                availableWidth = Math.Max(availableWidth, presenter.ActualWidth);
            }
        }

        var pageWidth = Renderer.Document.Pages[0].Size.Width;
        if (availableWidth <= 0 || pageWidth <= 0)
            return;

        Renderer.FitWidth = false;
        Renderer.Zoom = Math.Clamp(availableWidth / pageWidth, Renderer.ZoomMin, Renderer.ZoomMax);
    }

    private void ScrollContentPresenter_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_fitToWidth && e.WidthChanged)
            FitToAvailableWidth();
    }

    private void Viewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (Renderer.Document is null)
            return;

        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        if ((modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
        {
            _fitToWidth = false;
            var zoom = Renderer.Zoom;
            Renderer.FitWidth = false;
            Renderer.Zoom = e.Delta > 0
                ? Math.Min(zoom * ZoomStep, Renderer.ZoomMax)
                : Math.Max(zoom / ZoomStep, Renderer.ZoomMin);
            e.Handled = true;
            return;
        }

        if ((modifiers & System.Windows.Input.ModifierKeys.Shift) == 0)
            return;

        AttachScrollHandlers();
        var scrollViewer = _scrollViewers
            .Where(viewer => viewer.ScrollableWidth > 0)
            .MaxBy(viewer => viewer.ScrollableWidth);
        if (scrollViewer is not null)
            scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - e.Delta);

        e.Handled = true;
    }

    private void Renderer_ManipulationStarting(object sender, ManipulationStartingEventArgs e)
    {
        e.ManipulationContainer = Renderer;
        e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
        e.Handled = true;
    }

    private void Renderer_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
    {
        if (Renderer.Document is null)
            return;

        AttachScrollHandlers();
        var scrollViewer = _scrollViewers
            .OrderByDescending(viewer => viewer.ScrollableWidth + viewer.ScrollableHeight)
            .FirstOrDefault();
        if (scrollViewer is null)
            return;

        var delta = e.DeltaManipulation;
        var scale = (delta.Scale.X + delta.Scale.Y) / 2;
        if (Math.Abs(scale - 1) > 0.001)
        {
            _fitToWidth = false;
            Renderer.FitWidth = false;
            Renderer.Zoom = Math.Clamp(Renderer.Zoom * scale, Renderer.ZoomMin, Renderer.ZoomMax);
        }

        if (Math.Abs(delta.Translation.X) > 0.01)
            scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - delta.Translation.X);
        if (Math.Abs(delta.Translation.Y) > 0.01)
            scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - delta.Translation.Y);

        e.Handled = true;
    }

    private void AttachScrollHandlers()
    {
        foreach (var scrollViewer in FindVisualChildren<ScrollViewer>(Renderer))
        {
            scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;
            scrollViewer.ApplyTemplate();
            if (_scrollViewers.Add(scrollViewer)
                && scrollViewer.Template.FindName("PART_ScrollContentPresenter", scrollViewer)
                    is ScrollContentPresenter presenter)
            {
                presenter.SizeChanged += ScrollContentPresenter_SizeChanged;
            }
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
        where T : DependencyObject
    {
        if (root is T rootMatch)
            yield return rootMatch;

        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
                yield return match;

            foreach (var descendant in FindVisualChildren<T>(child))
                yield return descendant;
        }
    }

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            CopyText();
        }
        catch (Exception exception)
        {
            ShowClipboardError(exception);
        }
    }

    private void Capture_Click(object sender, RoutedEventArgs e) =>
        RaiseEvent(new RoutedEventArgs(ViewerCaptureEvents.CaptureRequestedEvent, this));

    private void PageNumber_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter || !int.TryParse(PageNumber.Text, out var page))
            return;

        Renderer.Page = Math.Clamp(page - 1, 0, Math.Max(0, Renderer.PageCount - 1));
        e.Handled = true;
    }

    private void ShowClipboardError(Exception exception) =>
        MessageBox.Show($"Der Inhalt konnte nicht in die Zwischenablage kopiert werden.\n\n{exception.Message}",
            "Floaty", MessageBoxButton.OK, MessageBoxImage.Error);

    private static WpfImage? FindPageImage(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is WpfImage image && image.Source is not null)
                return image;

            var result = FindPageImage(child);
            if (result is not null)
                return result;
        }

        return null;
    }
}
