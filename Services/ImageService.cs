using System.IO;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Floaty.Services;

public static class ImageService
{
    public static Task<BitmapSource> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Path.GetExtension(path).Equals(".webp", StringComparison.OrdinalIgnoreCase))
                return LoadWebP(path);

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return (BitmapSource)image;
        }, cancellationToken);
    }

    private static BitmapSource LoadWebP(string path)
    {
        using var stream = File.OpenRead(path);
        using var bitmap = SKBitmap.Decode(stream)
            ?? throw new InvalidDataException(LocalizationService.GetString("Error_WebpDecode"));
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidDataException(LocalizationService.GetString("Error_WebpConvert"));
        using var pngStream = encoded.AsStream();

        var result = new BitmapImage();
        result.BeginInit();
        result.CacheOption = BitmapCacheOption.OnLoad;
        result.StreamSource = pngStream;
        result.EndInit();
        result.Freeze();
        return result;
    }
}
