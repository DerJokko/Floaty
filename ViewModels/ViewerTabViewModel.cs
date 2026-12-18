using System.Windows.Media.Imaging;
using Floaty.Services;

namespace Floaty.ViewModels;

public sealed class ViewerTabViewModel : ViewModelBase
{
    private BitmapSource? _image;
    private int _lastPdfPageIndex;
    private double? _lastPdfScrollPosition;

    public ViewerTabViewModel(
        string path,
        DocumentKind kind,
        int lastPdfPageIndex = 0,
        double? lastPdfScrollPosition = null)
    {
        Path = System.IO.Path.GetFullPath(path);
        Kind = kind;
        _lastPdfPageIndex = Math.Max(0, lastPdfPageIndex);
        _lastPdfScrollPosition = lastPdfScrollPosition is { } position
            && double.IsFinite(position)
            && position >= 0
                ? position
                : null;
        Title = System.IO.Path.GetFileName(path);
        FileTypeTitle = System.IO.Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        if (string.IsNullOrEmpty(FileTypeTitle))
            FileTypeTitle = "FILE";
    }

    public string Path { get; }
    public string Title { get; }
    public string FileTypeTitle { get; }
    public DocumentKind Kind { get; }
    public bool IsImage => Kind == DocumentKind.Image;
    public bool IsPdf => Kind == DocumentKind.Pdf;

    public int LastPdfPageIndex
    {
        get => _lastPdfPageIndex;
        set
        {
            if (value >= 0)
                SetProperty(ref _lastPdfPageIndex, value);
        }
    }

    public double? LastPdfScrollPosition
    {
        get => _lastPdfScrollPosition;
        set
        {
            if (value is { } position && (!double.IsFinite(position) || position < 0))
                return;

            SetProperty(ref _lastPdfScrollPosition, value);
        }
    }

    public BitmapSource? Image
    {
        get => _image;
        set
        {
            if (SetProperty(ref _image, value))
            {
                OnPropertyChanged(nameof(ImageInformation));
            }
        }
    }

    public string ImageInformation => Image is null
        ? string.Empty
        : $"{Image.PixelWidth} × {Image.PixelHeight}";
}
