using System.ComponentModel;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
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
    private CancellationTokenSource? _loadCancellation;
    private readonly DispatcherTimer _scrollbarHideTimer;
    private readonly HashSet<ScrollViewer> _scrollViewers = [];
    private readonly HashSet<ScrollBar> _scrollBars = [];

    public PdfViewer()
    {
        InitializeComponent();
        _scrollbarHideTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(900)
        };
        _scrollbarHideTimer.Tick += ScrollbarHideTimer_Tick;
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
            ScheduleScrollbarHide();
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
        _scrollbarHideTimer.Stop();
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
        var zoom = Renderer.Zoom;
        Renderer.FitWidth = false;
        Renderer.Zoom = Math.Min(zoom * ZoomStep, Renderer.ZoomMax);
    }

    private void ZoomOut_Click(object sender, RoutedEventArgs e)
    {
        var zoom = Renderer.Zoom;
        Renderer.FitWidth = false;
        Renderer.Zoom = Math.Max(zoom / ZoomStep, Renderer.ZoomMin);
    }

    private void Fit_Click(object sender, RoutedEventArgs e) => Renderer.FitWidth = true;

    private void Viewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (Renderer.Document is null)
            return;

        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        if ((modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
        {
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
        {
            RevealScrollBars();
            scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - e.Delta);
        }

        e.Handled = true;
    }

    private void AttachScrollHandlers()
    {
        foreach (var scrollViewer in FindVisualChildren<ScrollViewer>(Renderer))
        {
            scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scrollViewer.ApplyTemplate();
            if (_scrollViewers.Add(scrollViewer))
            {
                scrollViewer.ScrollChanged += ScrollViewer_ScrollChanged;
                scrollViewer.PreviewMouseMove += ScrollViewer_PreviewMouseMove;
            }

            foreach (var scrollBar in FindVisualChildren<ScrollBar>(scrollViewer))
            {
                if (!_scrollBars.Add(scrollBar))
                    continue;

                scrollBar.Opacity = 1;
                scrollBar.Scroll += ScrollBar_Scroll;
                scrollBar.MouseEnter += ScrollBar_MouseEnter;
                scrollBar.MouseLeave += ScrollBar_MouseLeave;
            }
        }
    }

    private void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.HorizontalChange != 0 || e.VerticalChange != 0)
            RevealScrollBars();
    }

    private void ScrollViewer_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not ScrollViewer scrollViewer)
            return;

        var point = e.GetPosition(scrollViewer);
        var nearVerticalBar = scrollViewer.ScrollableHeight > 0
            && point.X >= scrollViewer.ActualWidth - 16;
        if (nearVerticalBar)
            RevealScrollBars();
    }

    private void ScrollBar_Scroll(object sender, ScrollEventArgs e) => RevealScrollBars();

    private void ScrollBar_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        RevealScrollBars();
        _scrollbarHideTimer.Stop();
    }

    private void ScrollBar_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) =>
        ScheduleScrollbarHide();

    private void RevealScrollBars()
    {
        _scrollbarHideTimer.Stop();
        foreach (var scrollBar in _scrollBars)
        {
            scrollBar.BeginAnimation(OpacityProperty, null);
            scrollBar.IsHitTestVisible = true;
            scrollBar.Opacity = 1;
        }

        SetVerticalScrollBarColumns(new GridLength(12));
        ScheduleScrollbarHide();
    }

    private void ScheduleScrollbarHide()
    {
        if (_scrollBars.Count == 0)
            return;

        _scrollbarHideTimer.Stop();
        _scrollbarHideTimer.Start();
    }

    private void ScrollbarHideTimer_Tick(object? sender, EventArgs e)
    {
        _scrollbarHideTimer.Stop();
        foreach (var scrollBar in _scrollBars)
        {
            if (scrollBar.IsMouseOver)
                continue;

            var animation = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
            animation.Completed += (_, _) =>
            {
                if (!scrollBar.IsMouseOver)
                {
                    scrollBar.IsHitTestVisible = false;
                    SetVerticalScrollBarColumns(new GridLength(0));
                }
            };
            scrollBar.BeginAnimation(OpacityProperty, animation);
        }
    }

    private void SetVerticalScrollBarColumns(GridLength width)
    {
        foreach (var scrollViewer in _scrollViewers)
        {
            if (scrollViewer.Template.FindName("PART_LayoutRoot", scrollViewer) is Grid grid
                && grid.ColumnDefinitions.Count > 1)
            {
                var verticalScrollBar = scrollViewer.Template.FindName(
                    "PART_VerticalScrollBar",
                    scrollViewer) as ScrollBar;
                grid.ColumnDefinitions[1].Width =
                    width.Value > 0 && verticalScrollBar?.Visibility != Visibility.Visible
                        ? new GridLength(0)
                        : width;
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
