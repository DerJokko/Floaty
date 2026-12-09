using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Floaty.Services;
using Floaty.ViewModels;

namespace Floaty.Views;

public partial class ImageViewer : UserControl, IRegionCropProvider
{
    private double _zoom = 1;
    private Point _lastPanPoint;
    private bool _isPanning;

    public ImageViewer()
    {
        InitializeComponent();
    }

    public BitmapSource? CreateCrop(Rect selection, FrameworkElement coordinateRoot)
    {
        if (SourceImage.Source is not BitmapSource source || SourceImage.ActualWidth <= 0 || SourceImage.ActualHeight <= 0)
            return null;

        var transform = SourceImage.TransformToAncestor(coordinateRoot).Inverse;
        if (transform is null)
            return null;

        var first = transform.Transform(new Point(selection.Left, selection.Top));
        var last = transform.Transform(new Point(selection.Right, selection.Bottom));
        var selected = new Rect(first, last);

        var sourceRatio = (double)source.PixelWidth / source.PixelHeight;
        var boxRatio = SourceImage.ActualWidth / SourceImage.ActualHeight;
        var contentWidth = sourceRatio > boxRatio ? SourceImage.ActualWidth : SourceImage.ActualHeight * sourceRatio;
        var contentHeight = sourceRatio > boxRatio ? SourceImage.ActualWidth / sourceRatio : SourceImage.ActualHeight;
        var offsetX = (SourceImage.ActualWidth - contentWidth) / 2;
        var offsetY = (SourceImage.ActualHeight - contentHeight) / 2;
        var imageBounds = new Rect(offsetX, offsetY, contentWidth, contentHeight);
        selected.Intersect(imageBounds);
        if (selected.IsEmpty || selected.Width < 1 || selected.Height < 1)
            return null;

        var x = (int)Math.Floor((selected.Left - offsetX) / contentWidth * source.PixelWidth);
        var y = (int)Math.Floor((selected.Top - offsetY) / contentHeight * source.PixelHeight);
        var right = (int)Math.Ceiling((selected.Right - offsetX) / contentWidth * source.PixelWidth);
        var bottom = (int)Math.Ceiling((selected.Bottom - offsetY) / contentHeight * source.PixelHeight);
        x = Math.Clamp(x, 0, source.PixelWidth - 1);
        y = Math.Clamp(y, 0, source.PixelHeight - 1);
        right = Math.Clamp(right, x + 1, source.PixelWidth);
        bottom = Math.Clamp(bottom, y + 1, source.PixelHeight);

        var crop = new CroppedBitmap(source, new Int32Rect(x, y, right - x, bottom - y));
        crop.Freeze();
        return crop;
    }

    private void Fit_Click(object sender, RoutedEventArgs e) => SetZoom(1);

    private void ActualSize_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewerTabViewModel { Image: { } image })
        {
            var scale = Math.Min(ScrollHost.ViewportWidth / image.PixelWidth, ScrollHost.ViewportHeight / image.PixelHeight);
            SetZoom(scale > 0 ? 1 / scale : 1);
        }
    }

    private void ScrollHost_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            var position = e.GetPosition(ScrollHost);
            ZoomAt(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), position);
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            ScrollHost.ScrollToHorizontalOffset(ScrollHost.HorizontalOffset - e.Delta);
            e.Handled = true;
        }
    }

    private void ScrollHost_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_zoom <= 1.01)
            return;

        _isPanning = true;
        _lastPanPoint = e.GetPosition(ScrollHost);
        ScrollHost.CaptureMouse();
        ScrollHost.Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void ScrollHost_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isPanning = false;
        ScrollHost.ReleaseMouseCapture();
        ScrollHost.Cursor = Cursors.Arrow;
    }

    private void ScrollHost_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning)
            return;

        var current = e.GetPosition(ScrollHost);
        ScrollHost.ScrollToHorizontalOffset(ScrollHost.HorizontalOffset - (current.X - _lastPanPoint.X));
        ScrollHost.ScrollToVerticalOffset(ScrollHost.VerticalOffset - (current.Y - _lastPanPoint.Y));
        _lastPanPoint = current;
    }

    private void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, 0.1, 10);
        ZoomTransform.ScaleX = _zoom;
        ZoomTransform.ScaleY = _zoom;
        ZoomLabel.Text = $"{_zoom:P0}";
    }

    private void ZoomAt(double zoom, Point position)
    {
        var newZoom = Math.Clamp(zoom, 0.1, 10);
        var scale = newZoom / _zoom;
        var horizontalOffset = (ScrollHost.HorizontalOffset + position.X) * scale - position.X;
        var verticalOffset = (ScrollHost.VerticalOffset + position.Y) * scale - position.Y;

        SetZoom(newZoom);
        ScrollHost.UpdateLayout();
        ScrollHost.ScrollToHorizontalOffset(horizontalOffset);
        ScrollHost.ScrollToVerticalOffset(verticalOffset);
    }
}
