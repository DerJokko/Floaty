using System.IO;
using Floaty.Services;
using SkiaSharp;

namespace Floaty.Tests;

public sealed class ImageServiceTests
{
    [Theory]
    [InlineData(".png", SKEncodedImageFormat.Png)]
    [InlineData(".webp", SKEncodedImageFormat.Webp)]
    public async Task LoadAsyncDecodesStandardAndWebpImages(string extension, SKEncodedImageFormat format)
    {
        var root = Path.Combine(Path.GetTempPath(), $"FloatyImageTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, $"image{extension}");
        try
        {
            using var bitmap = new SKBitmap(3, 2);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var encoded = image.Encode(format, 100);
            Assert.NotNull(encoded);
            File.WriteAllBytes(path, encoded.ToArray());

            var decoded = await ImageService.LoadAsync(path);

            Assert.Equal(3, decoded.PixelWidth);
            Assert.Equal(2, decoded.PixelHeight);
            Assert.True(decoded.IsFrozen);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
