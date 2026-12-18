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
    private bool _isFit = true;

    public ImageViewer()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FloatingToolbarLayout.Update(FloatingToolbar);
        FloatingToolbar.SizeChanged += (_, _) => FloatingToolbarLayout.Update(FloatingToolbar);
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

    private void Fit_Click(object sender, RoutedEventArgs e)
    {
        _isFit = true;
        SetZoom(1);
        CenterImage();
    }

    private void ActualSize_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewerTabViewModel { Image: { } image })
        {
            var scale = Math.Min(PanHost.ActualWidth / image.PixelWidth, PanHost.ActualHeight / image.PixelHeight);
            _isFit = false;
            SetZoom(scale > 0 ? 1 / scale : 1);
            CenterImage();
        }
    }

    private void Capture_Click(object sender, RoutedEventArgs e) =>
        RaiseEvent(new RoutedEventArgs(ViewerCaptureEvents.CaptureRequestedEvent, this));

    private void ImageViewer_Loaded(object sender, RoutedEventArgs e)
    {
        FloatingToolbarLayout.Update(FloatingToolbar);
        SetZoom(_zoom);
        CenterImage();
    }

    private void PanHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        SetZoom(_zoom);
        if (_isFit)
            CenterImage();
    }

    private void PanHost_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            var position = e.GetPosition(PanHost);
            ZoomAt(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), position);
            e.Handled = true;
            return;
        }

        if (_isFit)
            return;

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            PanTransform.X += e.Delta / 3d;
            e.Handled = true;
            return;
        }

        PanTransform.Y += e.Delta / 3d;
        e.Handled = true;
    }

    private void PanHost_ManipulationStarting(object sender, ManipulationStartingEventArgs e)
    {
        e.ManipulationContainer = PanHost;
        e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
        e.Handled = true;
    }

    private void PanHost_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
    {
        var delta = e.DeltaManipulation;
        var scale = (delta.Scale.X + delta.Scale.Y) / 2;
        if (Math.Abs(scale - 1) > 0.001)
            ZoomAt(_zoom * scale, e.ManipulationOrigin);

        if (Math.Abs(delta.Translation.X) > 0.01 || Math.Abs(delta.Translation.Y) > 0.01)
        {
            _isFit = false;
            PanTransform.X += delta.Translation.X;
            PanTransform.Y += delta.Translation.Y;
        }

        e.Handled = true;
    }

    private void PanHost_ManipulationInertiaStarting(object sender, ManipulationInertiaStartingEventArgs e)
    {
        e.TranslationBehavior = new InertiaTranslationBehavior
        {
            InitialVelocity = e.InitialVelocities.LinearVelocity,
            DesiredDeceleration = 0.001
        };
        e.Handled = true;
    }

    private void PanHost_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isFit)
            return;

        _isPanning = true;
        _lastPanPoint = e.GetPosition(PanHost);
        PanHost.CaptureMouse();
        PanHost.Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void PanHost_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isPanning = false;
        PanHost.ReleaseMouseCapture();
        PanHost.Cursor = Cursors.Arrow;
    }

    private void PanHost_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning)
            return;

        var current = e.GetPosition(PanHost);
        PanTransform.X += current.X - _lastPanPoint.X;
        PanTransform.Y += current.Y - _lastPanPoint.Y;
        _lastPanPoint = current;
    }

    private void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, 0.1, GetMaximumZoom());
        var imageScale = GetFitScale() * _zoom;
        ZoomTransform.ScaleX = imageScale;
        ZoomTransform.ScaleY = imageScale;
        UpdateZoomLabel();
    }

    private void ZoomAt(double zoom, Point position)
    {
        var newZoom = Math.Clamp(zoom, 0.1, GetMaximumZoom());
        var scale = newZoom / _zoom;
        var newTranslation = new Point(
            position.X - (position.X - PanTransform.X) * scale,
            position.Y - (position.Y - PanTransform.Y) * scale);

        _isFit = false;
        SetZoom(newZoom);
        PanTransform.X = newTranslation.X;
        PanTransform.Y = newTranslation.Y;
    }

    private double GetFitScale()
    {
        if (SourceImage.Source is not BitmapSource source || PanHost.ActualWidth <= 0 || PanHost.ActualHeight <= 0)
            return 1;

        return Math.Min(PanHost.ActualWidth / source.PixelWidth, PanHost.ActualHeight / source.PixelHeight);
    }

    private double GetMaximumZoom() => Math.Max(2, 1 / GetFitScale());

    private void CenterImage()
    {
        if (SourceImage.Source is not BitmapSource source)
        {
            PanTransform.X = 0;
            PanTransform.Y = 0;
            return;
        }

        var imageScale = GetFitScale() * _zoom;
        PanTransform.X = (PanHost.ActualWidth - source.PixelWidth * imageScale) / 2;
        PanTransform.Y = (PanHost.ActualHeight - source.PixelHeight * imageScale) / 2;
    }

    private void UpdateZoomLabel() => ZoomLabel.Text = $"{_zoom * GetFitScale():P0}";
}
