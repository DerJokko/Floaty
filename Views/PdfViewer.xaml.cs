using System.ComponentModel;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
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
    private const double PageHorizontalInset = 12;
    private const int PreviewRenderDpi = 54;
    private const float BitmapDpi = 96;
    private static readonly DependencyPropertyDescriptor? PageImageSourceDescriptor =
        DependencyPropertyDescriptor.FromProperty(WpfImage.SourceProperty, typeof(WpfImage));
    private CancellationTokenSource? _loadCancellation;
    private PdfDocument? _loadedDocument;
    private string? _loadingPath;
    private string? _loadedPath;
    private readonly HashSet<ScrollViewer> _scrollViewers = [];
    private readonly HashSet<int> _activeTouchIds = [];
    private readonly DispatcherTimer _wheelZoomTimer;
    private readonly DispatcherTimer _zoomOffsetTimer;
    private readonly DispatcherTimer _touchLongPressTimer;
    private readonly DispatcherTimer _touchInertiaTimer;
    private readonly DispatcherTimer _highResolutionRenderTimer;
    private readonly HashSet<WpfImage> _pageImages = [];
    private readonly Dictionary<WpfImage, (int PageIndex, BitmapSource Preview, BitmapSource HighResolution)>
        _highResolutionPages = [];
    private bool _fitToWidth;
    private int _currentPageIndex;
    private double? _pendingPageRestorePosition;
    private double? _pendingWheelZoom;
    private ScrollViewer? _pendingWheelZoomScrollViewer;
    private Point _pendingWheelZoomAnchor;
    private ScrollViewer? _pendingZoomScrollViewer;
    private double _pendingZoomHorizontalOffset;
    private double _pendingZoomVerticalOffset;
    private double _touchStartZoom;
    private double _touchZoomScale = 1;
    private UIElement? _touchPreviewElement;
    private Transform? _touchPreviewOriginalTransform;
    private ScaleTransform? _touchPreviewScaleTransform;
    private Point _touchPreviewAnchor;
    private Point _touchPreviewTransformCenter;
    private int? _touchSelectionId;
    private Point _touchSelectionStartPoint;
    private Point _touchPanLastPoint;
    private int _touchPanLastTimestamp;
    private Vector _touchPanVelocity;
    private DateTime _touchInertiaLastTick;
    private bool _isReplacingPageSource;
    private int _touchSelectionPageIndex = -1;
    private int _touchSelectionStartIndex = -1;
    private int _touchSelectionEndIndex = -1;
    private bool _isTouchSelecting;
    private bool _isTouchSelectionArmed;
    private bool _isTouchPanning;
    private bool _hasSelectionHandles;
    private Point _touchSelectionStartHandlePosition;
    private Point _touchSelectionEndHandlePosition;

    public PdfViewer()
    {
        InitializeComponent();
        DataContextChanged += Viewer_DataContextChanged;
        SizeChanged += (_, _) => FloatingToolbarLayout.Update(FloatingToolbar);
        FloatingToolbar.SizeChanged += (_, _) => FloatingToolbarLayout.Update(FloatingToolbar);
        _wheelZoomTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(220)
        };
        _wheelZoomTimer.Tick += WheelZoomTimer_Tick;
        _zoomOffsetTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(40)
        };
        _zoomOffsetTimer.Tick += ZoomOffsetTimer_Tick;
        _touchLongPressTimer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        _touchLongPressTimer.Tick += TouchLongPressTimer_Tick;
        _touchInertiaTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _touchInertiaTimer.Tick += TouchInertiaTimer_Tick;
        _highResolutionRenderTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _highResolutionRenderTimer.Tick += HighResolutionRenderTimer_Tick;
        DependencyPropertyDescriptor
            .FromProperty(PDFViewer.PageProperty, typeof(PDFViewer))
            ?.AddValueChanged(Renderer, (_, _) => UpdatePageLabel());
    }

    public void CopyText()
    {
        if (Renderer.Document is null)
            return;

        var text = GetTouchSelectionText() ?? Renderer.Document.GetSelectionText();
        if (!string.IsNullOrEmpty(text))
            ClipboardService.CopyText(text);
    }

    public BitmapSource? CreateCrop(Rect selection, FrameworkElement coordinateRoot)
    {
        if (Renderer.Document is null || Renderer.PageCount == 0)
            return null;

        var pageIndex = Math.Clamp(_currentPageIndex, 0, Renderer.PageCount - 1);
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
        FloatingToolbarLayout.Update(FloatingToolbar);
        AttachScrollHandlers();
        await LoadDocumentAsync();
    }

    private async void Viewer_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded)
        {
            FloatingToolbarLayout.Update(FloatingToolbar);
            await LoadDocumentAsync();
        }
    }

    private async Task LoadDocumentAsync()
    {
        if (DataContext is not ViewerTabViewModel { IsPdf: true } tab)
        {
            CancelDocumentLoad();
            ClearLoadedDocument();
            ErrorLabel.Visibility = Visibility.Collapsed;
            return;
        }

        if ((_loadedPath == tab.Path && Renderer.Document is not null)
            || (_loadingPath == tab.Path && _loadCancellation is not null))
        {
            return;
        }

        CancelDocumentLoad();
        ClearLoadedDocument();
        ErrorLabel.Visibility = Visibility.Collapsed;
        _loadCancellation = new CancellationTokenSource();
        var cancellation = _loadCancellation;
        _loadingPath = tab.Path;
        try
        {
            var document = await Task.Run(() => PdfDocument.Load(tab.Path), cancellation.Token);
            if (cancellation.IsCancellationRequested || !IsLoaded)
            {
                document.Dispose();
                return;
            }

            _pendingPageRestorePosition = tab.LastPdfScrollPosition ?? tab.LastPdfPageIndex;
            Renderer.Document = document;
            _loadedDocument = document;
            _loadedPath = tab.Path;
            _currentPageIndex = Math.Clamp(tab.LastPdfPageIndex, 0, document.PageCount - 1);
            _fitToWidth = true;
            AttachPageImageSourceHandlers();
            AttachScrollHandlers();
            FitToAvailableWidth();
            UpdatePageLabel();
            _ = Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(RestorePendingPagePosition));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            ErrorLabel.Text = $"{LocalizationService.GetString("Error_PdfOpen")}\n{exception.Message}";
            ErrorLabel.Visibility = Visibility.Visible;
        }
        finally
        {
            if (ReferenceEquals(_loadCancellation, cancellation))
                _loadingPath = null;
        }
    }

    private void CancelDocumentLoad()
    {
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        _loadCancellation = null;
        _loadingPath = null;
    }

    private void ClearLoadedDocument()
    {
        _highResolutionRenderTimer.Stop();
        RestoreHighResolutionPages();
        DetachPageImageSourceHandlers();
        _pendingPageRestorePosition = null;
        Renderer.Document = null;
        _loadedPath = null;
        _loadedDocument?.Dispose();
        _loadedDocument = null;
    }

    private void Viewer_Unloaded(object sender, RoutedEventArgs e)
    {
        _wheelZoomTimer.Stop();
        _zoomOffsetTimer.Stop();
        _touchLongPressTimer.Stop();
        _touchInertiaTimer.Stop();
        _highResolutionRenderTimer.Stop();
        _pendingWheelZoom = null;
        _pendingWheelZoomScrollViewer = null;
        _pendingZoomScrollViewer = null;
        RestoreTouchPreviewScale();
        _activeTouchIds.Clear();
        _touchSelectionId = null;
        _isTouchSelecting = false;
        _isTouchSelectionArmed = false;
        _isTouchPanning = false;
        _touchPanVelocity = default;
        _hasSelectionHandles = false;
        _touchZoomScale = 1;
        TouchSelectionOverlay.Children.Clear();
        CancelDocumentLoad();
        ClearLoadedDocument();
        ErrorLabel.Visibility = Visibility.Collapsed;
    }

    private void UpdatePageLabel()
    {
        if (Renderer.PageCount == 0)
            return;

        _currentPageIndex = Math.Clamp(_currentPageIndex, 0, Renderer.PageCount - 1);
        PageNumber.Text = (_currentPageIndex + 1).ToString();
        PageCountLabel.Text = $"/ {Renderer.PageCount}";
    }

    private void UpdateTabPdfPage()
    {
        if (DataContext is ViewerTabViewModel { IsPdf: true } tab
            && string.Equals(tab.Path, _loadedPath, StringComparison.OrdinalIgnoreCase))
            tab.LastPdfPageIndex = _currentPageIndex;
    }

    private void UpdateTabPdfScrollPosition(double scrollOffset, double pageHeight)
    {
        if (DataContext is ViewerTabViewModel { IsPdf: true } tab
            && string.Equals(tab.Path, _loadedPath, StringComparison.OrdinalIgnoreCase)
            && pageHeight > 0
            && double.IsFinite(pageHeight)
            && double.IsFinite(scrollOffset))
        {
            tab.LastPdfScrollPosition = scrollOffset / pageHeight;
        }
    }

    private void RestorePendingPagePosition()
    {
        if (_pendingPageRestorePosition is not { } pagePosition
            || _loadedDocument is not { } document
            || Renderer.PageCount == 0
            || DataContext is not ViewerTabViewModel { IsPdf: true } tab
            || !string.Equals(tab.Path, _loadedPath, StringComparison.OrdinalIgnoreCase)
            || !ReferenceEquals(Renderer.Document, document))
        {
            return;
        }

        Renderer.UpdateLayout();
        if (GetPrimaryScrollViewer() is not { } scrollViewer)
            return;

        var pageHeight = scrollViewer.ExtentHeight / Renderer.PageCount;
        if (pageHeight <= 0 || !double.IsFinite(pageHeight))
            return;

        var targetOffset = Math.Clamp(
            pagePosition * pageHeight,
            0,
            scrollViewer.ScrollableHeight);
        _pendingPageRestorePosition = null;
        _currentPageIndex = Math.Clamp(
            (int)Math.Floor((targetOffset + scrollViewer.ViewportHeight / 2) / pageHeight),
            0,
            Renderer.PageCount - 1);
        scrollViewer.ScrollToVerticalOffset(
            targetOffset);
        UpdateTabPdfPage();
        UpdateTabPdfScrollPosition(targetOffset, pageHeight);
        UpdatePageLabel();
        UpdateActivePageRender();
    }

    private void NavigateToPage(int page)
    {
        if (Renderer.PageCount == 0)
            return;

        AttachScrollHandlers();
        if (GetPrimaryScrollViewer() is not { } scrollViewer)
            return;

        var pageHeight = scrollViewer.ExtentHeight / Renderer.PageCount;
        if (pageHeight <= 0)
            return;

        _currentPageIndex = page;
        UpdateTabPdfPage();
        UpdatePageLabel();
        UpdateActivePageRender();
        var targetOffset = Math.Min(page * pageHeight, scrollViewer.ScrollableHeight);
        scrollViewer.ScrollToVerticalOffset(targetOffset);
        UpdateTabPdfScrollPosition(targetOffset, pageHeight);
    }

    private void PreviousPage_Click(object sender, RoutedEventArgs e) =>
        NavigateToPage(Math.Max(0, _currentPageIndex - 1));

    private void NextPage_Click(object sender, RoutedEventArgs e) =>
        NavigateToPage(Math.Min(Renderer.PageCount - 1, _currentPageIndex + 1));

    private void PreviousSection_Click(object sender, RoutedEventArgs e) =>
        ScrollToAdjacentSection(-1);

    private void NextSection_Click(object sender, RoutedEventArgs e) =>
        ScrollToAdjacentSection(1);

    private void ScrollToAdjacentSection(double direction)
    {
        if (GetPrimaryScrollViewer() is not { } scrollViewer
            || scrollViewer.ViewportHeight <= 0
            || !double.IsFinite(scrollViewer.ViewportHeight))
        {
            return;
        }

        var viewportHeight = scrollViewer.ViewportHeight;
        var overlap = Math.Min(48, viewportHeight * 0.08);
        var distance = Math.Max(1, viewportHeight - overlap);
        var targetOffset = Math.Clamp(
            scrollViewer.VerticalOffset + direction * distance,
            0,
            scrollViewer.ScrollableHeight);
        scrollViewer.ScrollToVerticalOffset(targetOffset);
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e)
    {
        ApplyPendingWheelZoom();
        _fitToWidth = false;
        ZoomAt(Math.Min(Renderer.Zoom * ZoomStep, Renderer.ZoomMax), GetViewportCenter());
    }

    private void ZoomOut_Click(object sender, RoutedEventArgs e)
    {
        ApplyPendingWheelZoom();
        _fitToWidth = false;
        ZoomAt(Math.Max(Renderer.Zoom / ZoomStep, Renderer.ZoomMin), GetViewportCenter());
    }

    private void Fit_Click(object sender, RoutedEventArgs e)
    {
        _wheelZoomTimer.Stop();
        _pendingWheelZoom = null;
        ApplyPendingZoomOffsets();
        RestoreTouchPreviewScale();
        _fitToWidth = true;
        AttachScrollHandlers();
        FitToAvailableWidth();
        UpdateActivePageRender();
    }

    private void FitToAvailableWidth()
    {
        if (!_fitToWidth || Renderer.Document is null || Renderer.PageCount == 0)
            return;

        AttachPageImageSourceHandlers();
        ConfigurePreviewRenderer();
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
        Renderer.Zoom = Math.Clamp(
            Math.Max(0, availableWidth - PageHorizontalInset) / pageWidth,
            Renderer.ZoomMin,
            Renderer.ZoomMax);
    }

    private void Renderer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Renderer.Document is not null)
            ConfigurePreviewRenderer();

        if (_fitToWidth && e.WidthChanged)
            FitToAvailableWidth();
    }

    private void ScrollContentPresenter_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_fitToWidth && e.WidthChanged)
            FitToAvailableWidth();
    }

    private void ConfigurePreviewRenderer()
    {
        // PdfiumViewer renders a range around the viewport; keep those pages half-size.
        if (Renderer.Dpi != PreviewRenderDpi)
            Renderer.Dpi = PreviewRenderDpi;

        var flags = Renderer.Flags | PdfRenderFlags.CorrectFromDpi;
        if (Renderer.Flags != flags)
            Renderer.Flags = flags;
    }

    private void AttachPageImageSourceHandlers()
    {
        if (PageImageSourceDescriptor is null)
            return;

        foreach (var image in Renderer.Items.OfType<WpfImage>())
        {
            if (_pageImages.Add(image))
                PageImageSourceDescriptor.AddValueChanged(image, PageImage_SourceChanged);
        }
    }

    private void DetachPageImageSourceHandlers()
    {
        if (PageImageSourceDescriptor is not null)
        {
            foreach (var image in _pageImages)
                PageImageSourceDescriptor.RemoveValueChanged(image, PageImage_SourceChanged);
        }

        _pageImages.Clear();
    }

    private void PageImage_SourceChanged(object? sender, EventArgs e)
    {
        if (_isReplacingPageSource || sender is not WpfImage image)
            return;

        if (_highResolutionPages.TryGetValue(image, out var renderedPage)
            && !ReferenceEquals(image.Source, renderedPage.HighResolution))
            _highResolutionPages.Remove(image);

        UpdateActivePageRender();
    }

    private void UpdateActivePageRender()
    {
        _highResolutionRenderTimer.Stop();
        _highResolutionRenderTimer.Start();
    }

    private HashSet<int> GetHighResolutionPageIndexes()
    {
        var visiblePages = new List<int>();
        for (var pageIndex = 0; pageIndex < Renderer.PageCount; pageIndex++)
        {
            if (IsPageVisible(pageIndex))
                visiblePages.Add(pageIndex);
        }

        var pageIndexes = visiblePages.ToHashSet();
        if (visiblePages.Count > 0)
        {
            var previousPage = visiblePages[0] - 1;
            var nextPage = visiblePages[^1] + 1;
            if (previousPage >= 0)
                pageIndexes.Add(previousPage);
            if (nextPage < Renderer.PageCount)
                pageIndexes.Add(nextPage);
        }

        return pageIndexes;
    }

    private void HighResolutionRenderTimer_Tick(object? sender, EventArgs e)
    {
        _highResolutionRenderTimer.Stop();
        if (Renderer.Document is not { } document)
            return;

        var targetPageIndexes = GetHighResolutionPageIndexes();
        foreach (var (image, renderedPage) in _highResolutionPages.ToArray())
        {
            var pageIndex = Renderer.Items.IndexOf(image);
            if (targetPageIndexes.Contains(pageIndex)
                && pageIndex == renderedPage.PageIndex
                && ReferenceEquals(Renderer.Items[pageIndex], image))
            {
                continue;
            }

            RestoreHighResolutionPage(image, renderedPage);
        }

        foreach (var pageIndex in targetPageIndexes)
        {
            if (pageIndex < 0
                || pageIndex >= Renderer.Items.Count
                || Renderer.Items[pageIndex] is not WpfImage image
                || image.Source is not BitmapSource source
                || image.ActualWidth <= 0
                || image.ActualHeight <= 0)
            {
                continue;
            }

            var preview = _highResolutionPages.TryGetValue(image, out var renderedPage)
                ? renderedPage.Preview
                : source;
            var dpi = VisualTreeHelper.GetDpi(Renderer);
            var outputWidth = Math.Max(1, (int)Math.Ceiling(image.ActualWidth * dpi.DpiScaleX));
            var outputHeight = Math.Max(1, (int)Math.Ceiling(image.ActualHeight * dpi.DpiScaleY));
            if (source.PixelWidth >= outputWidth && source.PixelHeight >= outputHeight)
                continue;

            using var rendered = document.Pages[pageIndex].Render(
                outputWidth,
                outputHeight,
                BitmapDpi,
                BitmapDpi,
                PdfRotation.Rotate0,
                PdfRenderFlags.None);
            using var stream = new MemoryStream();
            rendered.Save(stream, ImageFormat.Png);
            stream.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();

            _highResolutionPages[image] = (pageIndex, preview, bitmap);
            try
            {
                _isReplacingPageSource = true;
                image.Source = bitmap;
            }
            finally
            {
                _isReplacingPageSource = false;
            }
        }
    }

    private bool IsPageVisible(int pageIndex)
    {
        var scrollViewer = GetPrimaryScrollViewer();
        var presenter = scrollViewer?.Template.FindName("PART_ScrollContentPresenter", scrollViewer)
            as ScrollContentPresenter;
        var container = Renderer.ItemContainerGenerator.ContainerFromIndex(pageIndex) as FrameworkElement;
        if (presenter is null || container is null)
            return false;

        var bounds = container.TransformToAncestor(presenter)
            .TransformBounds(new Rect(container.RenderSize));
        return bounds.IntersectsWith(new Rect(0, 0, presenter.ActualWidth, presenter.ActualHeight));
    }

    private void RestoreHighResolutionPages()
    {
        foreach (var (image, renderedPage) in _highResolutionPages.ToArray())
            RestoreHighResolutionPage(image, renderedPage);
    }

    private void RestoreHighResolutionPage(
        WpfImage image,
        (int PageIndex, BitmapSource Preview, BitmapSource HighResolution) renderedPage)
    {
        _highResolutionPages.Remove(image);
        if (!ReferenceEquals(image.Source, renderedPage.HighResolution))
            return;

        try
        {
            _isReplacingPageSource = true;
            image.Source = renderedPage.Preview;
        }
        finally
        {
            _isReplacingPageSource = false;
        }
    }

    private void Viewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (Renderer.Document is null)
            return;

        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        if ((modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
        {
            AttachScrollHandlers();
            var zoomScrollViewer = GetPrimaryScrollViewer();
            if (zoomScrollViewer is not null)
            {
                var zoom = _pendingWheelZoom ?? Renderer.Zoom;
                _pendingWheelZoom = Math.Clamp(
                    zoom * Math.Pow(ZoomStep, e.Delta / 120d),
                    Renderer.ZoomMin,
                    Renderer.ZoomMax);
                _pendingWheelZoomScrollViewer = zoomScrollViewer;
                _pendingWheelZoomAnchor = e.GetPosition(zoomScrollViewer);
                _fitToWidth = false;
                _wheelZoomTimer.Stop();
                _wheelZoomTimer.Start();
            }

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

    private void WheelZoomTimer_Tick(object? sender, EventArgs e) => ApplyPendingWheelZoom();

    private void ApplyPendingWheelZoom()
    {
        _wheelZoomTimer.Stop();
        if (_pendingWheelZoom is not { } zoom || _pendingWheelZoomScrollViewer is not { } scrollViewer)
            return;

        _pendingWheelZoom = null;
        _pendingWheelZoomScrollViewer = null;
        ZoomAt(zoom, scrollViewer, _pendingWheelZoomAnchor);
    }

    private void ZoomAt(double zoom, Point viewportPosition)
    {
        AttachScrollHandlers();
        if (GetPrimaryScrollViewer() is { } scrollViewer)
            ZoomAt(zoom, scrollViewer, viewportPosition);
    }

    private void ZoomAt(double zoom, ScrollViewer scrollViewer, Point viewportPosition)
    {
        if (Renderer.Document is null)
            return;

        var targetZoom = Math.Clamp(zoom, Renderer.ZoomMin, Renderer.ZoomMax);
        var zoomRatio = targetZoom / Renderer.Zoom;
        if (Math.Abs(zoomRatio - 1) < 0.0001)
            return;

        var previousHorizontalOffset = ReferenceEquals(_pendingZoomScrollViewer, scrollViewer)
            ? _pendingZoomHorizontalOffset
            : scrollViewer.HorizontalOffset;
        var previousVerticalOffset = ReferenceEquals(_pendingZoomScrollViewer, scrollViewer)
            ? _pendingZoomVerticalOffset
            : scrollViewer.VerticalOffset;
        _pendingZoomScrollViewer = scrollViewer;
        _pendingZoomHorizontalOffset =
            (previousHorizontalOffset + viewportPosition.X) * zoomRatio - viewportPosition.X;
        _pendingZoomVerticalOffset =
            (previousVerticalOffset + viewportPosition.Y) * zoomRatio - viewportPosition.Y;
        _zoomOffsetTimer.Stop();
        _zoomOffsetTimer.Start();

        _fitToWidth = false;
        Renderer.FitWidth = false;
        PreparePageFramesForZoom(targetZoom);
        Renderer.Zoom = targetZoom;
    }

    private void PreparePageFramesForZoom(double zoom)
    {
        if (Renderer.Document is not { PageCount: > 0 } document
            || Renderer.Items.Count == 0)
        {
            return;
        }

        var pageSize = document.Pages[0].Size;
        var width = pageSize.Width * zoom;
        var height = pageSize.Height * zoom;
        foreach (var item in Renderer.Items)
        {
            if (item is not WpfImage image)
                continue;

            if (image.LayoutTransform is ScaleTransform transform)
            {
                transform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                transform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                transform.ScaleX = 1;
                transform.ScaleY = 1;
            }

            image.Width = width;
            image.Height = height;
        }
    }

    private void ZoomOffsetTimer_Tick(object? sender, EventArgs e) => ApplyPendingZoomOffsets();

    private void ApplyPendingZoomOffsets()
    {
        _zoomOffsetTimer.Stop();
        if (_pendingZoomScrollViewer is not { } scrollViewer)
            return;

        var horizontalOffset = _pendingZoomHorizontalOffset;
        var verticalOffset = _pendingZoomVerticalOffset;
        _pendingZoomScrollViewer = null;
        scrollViewer.ScrollToHorizontalOffset(horizontalOffset);
        scrollViewer.ScrollToVerticalOffset(verticalOffset);
    }

    private ScrollViewer? GetPrimaryScrollViewer() =>
        _scrollViewers
            .OrderByDescending(viewer => viewer.ScrollableWidth + viewer.ScrollableHeight)
            .FirstOrDefault();

    private Point GetViewportCenter()
    {
        AttachScrollHandlers();
        var scrollViewer = GetPrimaryScrollViewer();
        return scrollViewer is null
            ? new Point(Renderer.ActualWidth / 2, Renderer.ActualHeight / 2)
            : new Point(scrollViewer.ViewportWidth / 2, scrollViewer.ViewportHeight / 2);
    }

    private void Renderer_ManipulationStarting(object sender, ManipulationStartingEventArgs e)
    {
        ApplyPendingWheelZoom();
        e.ManipulationContainer = Renderer;
        e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
        _touchStartZoom = Renderer.Zoom;
        _touchZoomScale = 1;
        _touchPreviewAnchor = new Point(double.NaN, double.NaN);
        e.Handled = true;
    }

    private void Renderer_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
    {
        if (Renderer.Document is null || _activeTouchIds.Count < 2)
        {
            e.Handled = true;
            return;
        }

        AttachScrollHandlers();
        var scrollViewer = GetPrimaryScrollViewer();
        if (scrollViewer is null)
            return;

        var delta = e.DeltaManipulation;
        var scale = (delta.Scale.X + delta.Scale.Y) / 2;
        if (Math.Abs(scale - 1) > 0.001)
        {
            var minimumScale = Renderer.ZoomMin / _touchStartZoom;
            var maximumScale = Renderer.ZoomMax / _touchStartZoom;
            _touchZoomScale = Math.Clamp(_touchZoomScale * scale, minimumScale, maximumScale);
            ApplyTouchPreviewScale(scrollViewer, _touchZoomScale, e.ManipulationOrigin);
        }

        if (Math.Abs(delta.Translation.X) > 0.01)
            scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - delta.Translation.X);
        if (Math.Abs(delta.Translation.Y) > 0.01)
            scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - delta.Translation.Y);

        e.Handled = true;
    }

    private void Renderer_ManipulationCompleted(object sender, ManipulationCompletedEventArgs e)
    {
        var targetZoom = _touchStartZoom * _touchZoomScale;
        RestoreTouchPreviewScale();
        if (_touchZoomScale > 1.001 || _touchZoomScale < 0.999)
        {
            var scrollViewer = GetPrimaryScrollViewer();
            if (scrollViewer is not null)
            {
                var anchor = double.IsNaN(_touchPreviewAnchor.X)
                    ? new Point(scrollViewer.ViewportWidth / 2, scrollViewer.ViewportHeight / 2)
                    : Renderer.TranslatePoint(_touchPreviewAnchor, scrollViewer);
                ZoomAt(targetZoom, scrollViewer, anchor);
            }
        }

        _touchZoomScale = 1;
        e.Handled = true;
    }

    private void ApplyTouchPreviewScale(ScrollViewer scrollViewer, double scale, Point rendererAnchor)
    {
        if (_touchPreviewScaleTransform is null)
        {
            var presenter = scrollViewer.Template.FindName("PART_ScrollContentPresenter", scrollViewer)
                as ScrollContentPresenter;
            if (presenter is null || VisualTreeHelper.GetChildrenCount(presenter) == 0)
                return;

            _touchPreviewElement = VisualTreeHelper.GetChild(presenter, 0) as UIElement;
            if (_touchPreviewElement is null)
                return;

            _touchPreviewOriginalTransform = _touchPreviewElement.RenderTransform;
            var transformGroup = new TransformGroup();
            if (_touchPreviewOriginalTransform is not null)
                transformGroup.Children.Add(_touchPreviewOriginalTransform);
            _touchPreviewScaleTransform = new ScaleTransform();
            transformGroup.Children.Add(_touchPreviewScaleTransform);
            _touchPreviewElement.RenderTransform = transformGroup;
            _touchPreviewAnchor = rendererAnchor;
            _touchPreviewTransformCenter = Renderer.TranslatePoint(rendererAnchor, _touchPreviewElement);
        }

        _touchPreviewScaleTransform.CenterX = _touchPreviewTransformCenter.X;
        _touchPreviewScaleTransform.CenterY = _touchPreviewTransformCenter.Y;
        _touchPreviewScaleTransform.ScaleX = scale;
        _touchPreviewScaleTransform.ScaleY = scale;
    }

    private void RestoreTouchPreviewScale()
    {
        if (_touchPreviewElement is not null && _touchPreviewOriginalTransform is not null)
            _touchPreviewElement.RenderTransform = _touchPreviewOriginalTransform;

        _touchPreviewElement = null;
        _touchPreviewOriginalTransform = null;
        _touchPreviewScaleTransform = null;
    }

    private void Renderer_PreviewTouchDown(object sender, TouchEventArgs e)
    {
        _touchInertiaTimer.Stop();
        _touchPanVelocity = default;
        _activeTouchIds.Add(e.TouchDevice.Id);
        if (_activeTouchIds.Count == 1)
        {
            _touchSelectionId = e.TouchDevice.Id;
            _touchSelectionStartPoint = e.GetTouchPoint(Renderer).Position;
            _touchPanLastPoint = _touchSelectionStartPoint;
            _touchPanLastTimestamp = e.Timestamp;
            _isTouchSelecting = false;
            _isTouchSelectionArmed = false;
            if (TryHitSelectionHandle(_touchSelectionStartPoint, out var isStartHandle))
            {
                var lowerIndex = Math.Min(_touchSelectionStartIndex, _touchSelectionEndIndex);
                var upperIndex = Math.Max(_touchSelectionStartIndex, _touchSelectionEndIndex);
                _touchSelectionStartIndex = isStartHandle ? upperIndex : lowerIndex;
                _touchSelectionEndIndex = isStartHandle ? lowerIndex : upperIndex;
                _isTouchSelecting = true;
                _isTouchSelectionArmed = true;
                DrawTouchSelection();
                return;
            }

            ClearTouchSelection();
            _touchLongPressTimer.Stop();
            _touchLongPressTimer.Start();
            return;
        }

        _touchLongPressTimer.Stop();
        _touchSelectionId = null;
        _isTouchSelecting = false;
        _isTouchSelectionArmed = false;
        _isTouchPanning = false;
        ClearTouchSelection();
    }

    private void Renderer_PreviewTouchMove(object sender, TouchEventArgs e)
    {
        if (_activeTouchIds.Count != 1 || _touchSelectionId != e.TouchDevice.Id)
            return;

        var point = e.GetTouchPoint(Renderer).Position;
        if (_isTouchPanning)
        {
            PanWithTouch(point, e.Timestamp);
            e.Handled = true;
            return;
        }

        if (!_isTouchSelectionArmed)
        {
            e.Handled = true;
            if ((point - _touchSelectionStartPoint).Length >= 8)
            {
                _touchLongPressTimer.Stop();
                _isTouchPanning = true;
                PanWithTouch(point, e.Timestamp);
            }
            return;
        }

        if (!_isTouchSelecting && (point - _touchSelectionStartPoint).Length >= 6)
        {
            _isTouchSelecting = true;
            BeginTouchTextSelection(_touchSelectionStartPoint);
        }

        if (_isTouchSelecting)
        {
            UpdateTouchTextSelection(point);
            e.Handled = true;
        }
    }

    private void Renderer_PreviewTouchUp(object sender, TouchEventArgs e)
    {
        _touchLongPressTimer.Stop();
        if (_touchSelectionId == e.TouchDevice.Id && _isTouchPanning)
        {
            PanWithTouch(e.GetTouchPoint(Renderer).Position, e.Timestamp);
            StartTouchInertia();
        }

        if (_touchSelectionId == e.TouchDevice.Id && _isTouchSelecting)
        {
            UpdateTouchTextSelection(e.GetTouchPoint(Renderer).Position);
            CopyTouchSelection();
            e.Handled = true;
        }

        _activeTouchIds.Remove(e.TouchDevice.Id);
        if (_activeTouchIds.Count == 0)
        {
            _touchSelectionId = null;
            _isTouchSelecting = false;
            _isTouchSelectionArmed = false;
            _isTouchPanning = false;
        }
    }

    private void Renderer_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_activeTouchIds.Count == 0)
            ClearTouchSelection();
    }

    private void PanWithTouch(Point current, int timestamp)
    {
        AttachScrollHandlers();
        if (GetPrimaryScrollViewer() is { } scrollViewer)
        {
            var delta = current - _touchPanLastPoint;
            scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - delta.X);
            scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - delta.Y);

            var elapsedMilliseconds = Math.Max(1, timestamp - _touchPanLastTimestamp);
            var sampleVelocity = new Vector(
                -delta.X / elapsedMilliseconds,
                -delta.Y / elapsedMilliseconds);
            _touchPanVelocity = _touchPanVelocity * 0.65 + sampleVelocity * 0.35;
        }

        _touchPanLastPoint = current;
        _touchPanLastTimestamp = timestamp;
    }

    private void StartTouchInertia()
    {
        if (_touchPanVelocity.Length < 0.035)
        {
            _touchPanVelocity = default;
            return;
        }

        _touchInertiaLastTick = DateTime.UtcNow;
        _touchInertiaTimer.Start();
    }

    private void TouchInertiaTimer_Tick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        var elapsedSeconds = Math.Clamp((now - _touchInertiaLastTick).TotalSeconds, 0.001, 0.05);
        _touchInertiaLastTick = now;
        if (GetPrimaryScrollViewer() is not { } scrollViewer)
        {
            _touchInertiaTimer.Stop();
            _touchPanVelocity = default;
            return;
        }

        scrollViewer.ScrollToHorizontalOffset(
            scrollViewer.HorizontalOffset + _touchPanVelocity.X * elapsedSeconds * 1000);
        scrollViewer.ScrollToVerticalOffset(
            scrollViewer.VerticalOffset + _touchPanVelocity.Y * elapsedSeconds * 1000);

        _touchPanVelocity *= Math.Exp(-elapsedSeconds / 0.28);
        if (_touchPanVelocity.Length < 0.035)
        {
            _touchInertiaTimer.Stop();
            _touchPanVelocity = default;
        }
    }

    private void TouchLongPressTimer_Tick(object? sender, EventArgs e)
    {
        _touchLongPressTimer.Stop();
        if (_activeTouchIds.Count == 1 && _touchSelectionId is not null)
            _isTouchSelectionArmed = true;
    }

    private bool TryHitSelectionHandle(Point rendererPoint, out bool isStartHandle)
    {
        isStartHandle = false;
        if (!_hasSelectionHandles)
            return false;

        var point = Renderer.TranslatePoint(rendererPoint, TouchSelectionOverlay);
        const double hitRadius = 22;
        var startDistance = (point - _touchSelectionStartHandlePosition).Length;
        var endDistance = (point - _touchSelectionEndHandlePosition).Length;
        if (startDistance > hitRadius && endDistance > hitRadius)
            return false;

        isStartHandle = startDistance <= endDistance;
        return true;
    }

    private void ClearTouchSelection()
    {
        TouchSelectionOverlay.Children.Clear();
        _hasSelectionHandles = false;
        _touchSelectionPageIndex = -1;
        _touchSelectionStartIndex = -1;
        _touchSelectionEndIndex = -1;
    }

    private void BeginTouchTextSelection(Point startPoint)
    {
        ClearTouchSelection();
        if (!TryGetPageAt(startPoint, out var pageIndex, out var image, out var imagePoint))
            return;

        var page = Renderer.Document?.Pages[pageIndex];
        if (page is null)
            return;

        var charIndex = GetCharacterIndex(page, image, imagePoint);
        if (charIndex < 0)
            return;

        _touchSelectionPageIndex = pageIndex;
        _touchSelectionStartIndex = charIndex;
        _touchSelectionEndIndex = charIndex;
        DrawTouchSelection();
    }

    private void UpdateTouchTextSelection(Point rendererPoint)
    {
        if (_touchSelectionPageIndex < 0
            || Renderer.Document is not { } document
            || _touchSelectionPageIndex >= document.PageCount)
        {
            return;
        }

        var container = Renderer.ItemContainerGenerator.ContainerFromIndex(_touchSelectionPageIndex);
        var image = container is null ? null : FindPageImage(container);
        if (image is null || image.ActualWidth <= 0 || image.ActualHeight <= 0)
            return;

        var imagePoint = Renderer.TranslatePoint(rendererPoint, image);
        imagePoint.X = Math.Clamp(imagePoint.X, 0, image.ActualWidth);
        imagePoint.Y = Math.Clamp(imagePoint.Y, 0, image.ActualHeight);
        var charIndex = GetCharacterIndex(document.Pages[_touchSelectionPageIndex], image, imagePoint);
        if (charIndex < 0)
            return;

        _touchSelectionEndIndex = charIndex;
        DrawTouchSelection();
    }

    private bool TryGetPageAt(Point rendererPoint, out int pageIndex, out WpfImage image, out Point imagePoint)
    {
        if (Renderer.Document is { } document)
        {
            for (var index = 0; index < document.PageCount; index++)
            {
                var container = Renderer.ItemContainerGenerator.ContainerFromIndex(index);
                var candidate = container is null ? null : FindPageImage(container);
                if (candidate is null || candidate.ActualWidth <= 0 || candidate.ActualHeight <= 0)
                    continue;

                var point = Renderer.TranslatePoint(rendererPoint, candidate);
                if (point.X < 0 || point.Y < 0
                    || point.X > candidate.ActualWidth || point.Y > candidate.ActualHeight)
                {
                    continue;
                }

                pageIndex = index;
                image = candidate;
                imagePoint = point;
                return true;
            }
        }

        pageIndex = -1;
        image = null!;
        imagePoint = default;
        return false;
    }

    private static int GetCharacterIndex(PdfPage page, WpfImage image, Point imagePoint)
    {
        var pageSize = page.Size;
        var scaleX = image.ActualWidth / pageSize.Width;
        var scaleY = image.ActualHeight / pageSize.Height;
        if (scaleX <= 0 || scaleY <= 0)
            return -1;

        var pagePoint = page.DeviceToPage(new Point(imagePoint.X / scaleX, imagePoint.Y / scaleY));
        return page.GetCharIndexAtPos(pagePoint.X, pagePoint.Y, 5, 5);
    }

    private void DrawTouchSelection()
    {
        TouchSelectionOverlay.Children.Clear();
        _hasSelectionHandles = false;
        if (Renderer.Document is not { } document
            || _touchSelectionPageIndex < 0
            || _touchSelectionStartIndex < 0
            || _touchSelectionEndIndex < 0)
        {
            return;
        }

        var container = Renderer.ItemContainerGenerator.ContainerFromIndex(_touchSelectionPageIndex);
        var image = container is null ? null : FindPageImage(container);
        if (image is null || image.ActualWidth <= 0 || image.ActualHeight <= 0)
            return;

        var page = document.Pages[_touchSelectionPageIndex];
        var startIndex = Math.Min(_touchSelectionStartIndex, _touchSelectionEndIndex);
        var endIndex = Math.Max(_touchSelectionStartIndex, _touchSelectionEndIndex);
        var characterCount = Math.Abs(_touchSelectionEndIndex - _touchSelectionStartIndex) + 1;
        var scaleX = image.ActualWidth / page.Size.Width;
        var scaleY = image.ActualHeight / page.Size.Height;
        var bounds = page.GetTextBounds(startIndex, characterCount);
        foreach (var bound in bounds)
        {
            var topLeft = image.TranslatePoint(new Point(bound.Left * scaleX, bound.Top * scaleY), TouchSelectionOverlay);
            var bottomRight = image.TranslatePoint(new Point(bound.Right * scaleX, bound.Bottom * scaleY), TouchSelectionOverlay);
            var rect = new Rect(topLeft, bottomRight);
            var highlight = new Rectangle
            {
                Width = rect.Width,
                Height = rect.Height,
                Fill = Renderer.SelectionBrush,
                Stroke = Renderer.SelectionBorderBrush,
                StrokeThickness = Renderer.SelectionBorderThickness
            };
            Canvas.SetLeft(highlight, rect.Left);
            Canvas.SetTop(highlight, rect.Top);
            TouchSelectionOverlay.Children.Add(highlight);
        }

        var startBounds = page.GetTextBounds(startIndex, 1);
        var endBounds = page.GetTextBounds(endIndex, 1);
        if (startBounds.Count == 0 || endBounds.Count == 0)
            return;

        var startAnchor = image.TranslatePoint(
            new Point(startBounds[0].Left * scaleX, startBounds[0].Bottom * scaleY),
            TouchSelectionOverlay);
        var endAnchor = image.TranslatePoint(
            new Point(endBounds[^1].Right * scaleX, endBounds[^1].Bottom * scaleY),
            TouchSelectionOverlay);
        _touchSelectionStartHandlePosition = AddTouchSelectionHandle(startAnchor);
        _touchSelectionEndHandlePosition = AddTouchSelectionHandle(endAnchor);
        _hasSelectionHandles = true;
    }

    private Point AddTouchSelectionHandle(Point textAnchor)
    {
        var center = new Point(textAnchor.X, textAnchor.Y + 28);
        var stem = new Line
        {
            X1 = textAnchor.X,
            Y1 = textAnchor.Y,
            X2 = center.X,
            Y2 = center.Y,
            Stroke = Renderer.SelectionBorderBrush,
            StrokeThickness = 2
        };
        TouchSelectionOverlay.Children.Add(stem);

        const double diameter = 14;
        var handle = new Ellipse
        {
            Width = diameter,
            Height = diameter,
            Fill = Renderer.SelectionBorderBrush,
            Stroke = Brushes.White,
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(handle, center.X - diameter / 2);
        Canvas.SetTop(handle, center.Y - diameter / 2);
        TouchSelectionOverlay.Children.Add(handle);
        return center;
    }

    private void CopyTouchSelection()
    {
        var text = GetTouchSelectionText();
        if (text is null)
            return;

        try
        {
            ClipboardService.CopyText(text);
        }
        catch (Exception exception)
        {
            ShowClipboardError(exception);
        }
    }

    private string? GetTouchSelectionText()
    {
        if (Renderer.Document is not { } document
            || _touchSelectionPageIndex < 0
            || _touchSelectionPageIndex >= document.PageCount
            || _touchSelectionStartIndex < 0
            || _touchSelectionEndIndex < 0)
        {
            return null;
        }

        var startIndex = Math.Min(_touchSelectionStartIndex, _touchSelectionEndIndex);
        var characterCount = Math.Abs(_touchSelectionEndIndex - _touchSelectionStartIndex) + 1;
        return document.Pages[_touchSelectionPageIndex].GetText(startIndex, characterCount);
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
                scrollViewer.ScrollChanged += ScrollViewer_ScrollChanged;
            }
        }
    }

    private void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is ScrollViewer scrollViewer
            && ReferenceEquals(scrollViewer, GetPrimaryScrollViewer())
            && Renderer.PageCount > 0
            && _pendingPageRestorePosition is null)
        {
            var pageHeight = e.ExtentHeight / Renderer.PageCount;
            if (pageHeight > 0 && double.IsFinite(pageHeight))
            {
                if (Math.Abs(e.VerticalChange) > 0.01)
                {
                    UpdateTabPdfScrollPosition(scrollViewer.VerticalOffset, pageHeight);
                    if (Math.Abs(e.ExtentHeightChange) <= 0.01)
                    {
                        var visiblePage = (int)Math.Floor(
                            (scrollViewer.VerticalOffset + scrollViewer.ViewportHeight / 2) / pageHeight);
                        var nextPageIndex = Math.Clamp(visiblePage, 0, Renderer.PageCount - 1);
                        if (nextPageIndex != _currentPageIndex)
                        {
                            _currentPageIndex = nextPageIndex;
                            UpdateTabPdfPage();
                            UpdatePageLabel();
                        }

                        UpdateActivePageRender();
                    }
                }
                else if (Math.Abs(e.ExtentHeightChange) > 0.01)
                {
                    UpdateTabPdfScrollPosition(scrollViewer.VerticalOffset, pageHeight);
                }
            }
        }

        if (ReferenceEquals(sender, _pendingZoomScrollViewer)
            && (Math.Abs(e.ExtentWidthChange) > 0.01 || Math.Abs(e.ExtentHeightChange) > 0.01))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ApplyPendingZoomOffsets));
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

        NavigateToPage(Math.Clamp(page - 1, 0, Math.Max(0, Renderer.PageCount - 1)));
        e.Handled = true;
    }

    private void ShowClipboardError(Exception exception) =>
        MessageBox.Show($"{LocalizationService.GetString("Error_CopyPdfText")}\n\n{exception.Message}",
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
