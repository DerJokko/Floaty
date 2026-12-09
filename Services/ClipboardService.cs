using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floaty.Services;

public interface IRegionCropProvider
{
    BitmapSource? CreateCrop(Rect selection, FrameworkElement coordinateRoot);
}

public static class ClipboardService
{
    public static void CopyText(string text)
    {
        if (!string.IsNullOrEmpty(text))
            Clipboard.SetText(text);
    }

    public static void CopyImage(BitmapSource image) => Clipboard.SetImage(image);

    public static BitmapSource RenderElement(FrameworkElement element)
    {
        var width = Math.Max(1, (int)Math.Ceiling(element.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(element.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        bitmap.Freeze();
        return bitmap;
    }

    public static BitmapSource Crop(BitmapSource source, Rect selection, FrameworkElement coordinateRoot)
    {
        var scaleX = source.PixelWidth / coordinateRoot.ActualWidth;
        var scaleY = source.PixelHeight / coordinateRoot.ActualHeight;
        var left = Math.Clamp((int)Math.Floor(selection.Left * scaleX), 0, source.PixelWidth - 1);
        var top = Math.Clamp((int)Math.Floor(selection.Top * scaleY), 0, source.PixelHeight - 1);
        var right = Math.Clamp((int)Math.Ceiling(selection.Right * scaleX), left + 1, source.PixelWidth);
        var bottom = Math.Clamp((int)Math.Ceiling(selection.Bottom * scaleY), top + 1, source.PixelHeight);
        var cropped = new CroppedBitmap(source, new Int32Rect(left, top, right - left, bottom - top));
        cropped.Freeze();
        return cropped;
    }
}
