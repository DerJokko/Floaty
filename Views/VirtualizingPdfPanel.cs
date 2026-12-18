using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Floaty.Views;

public sealed class VirtualizingPdfPanel : VirtualizingPanel, IScrollInfo
{
    private const double LineScrollAmount = 48;
    private readonly TranslateTransform _offsetTransform = new();
    private double _extentWidth;
    private double _extentHeight;
    private double _viewportWidth;
    private double _viewportHeight;
    private double _horizontalOffset;
    private double _verticalOffset;
    private double _itemWidth;
    private double _itemHeight;
    private bool _canHorizontallyScroll = true;
    private bool _canVerticallyScroll = true;
    private ScrollViewer? _scrollOwner;
    private ItemContainerGenerator? OwnerGenerator => ItemsControl.GetItemsOwner(this)?.ItemContainerGenerator;

    public VirtualizingPdfPanel() => ClipToBounds = true;

    public bool CanHorizontallyScroll
    {
        get => _canHorizontallyScroll;
        set => _canHorizontallyScroll = value;
    }

    public bool CanVerticallyScroll
    {
        get => _canVerticallyScroll;
        set => _canVerticallyScroll = value;
    }

    public double ExtentHeight => _extentHeight;
    public double ExtentWidth => _extentWidth;
    public double HorizontalOffset => _horizontalOffset;
    public double VerticalOffset => _verticalOffset;
    public double ViewportHeight => _viewportHeight;
    public double ViewportWidth => _viewportWidth;

    public ScrollViewer? ScrollOwner
    {
        get => _scrollOwner;
        set => _scrollOwner = value;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var owner = ItemsControl.GetItemsOwner(this);
        var itemCount = owner?.Items.Count ?? 0;
        _viewportWidth = GetViewportDimension(availableSize.Width, _scrollOwner?.ActualWidth ?? 0);
        _viewportHeight = GetViewportDimension(availableSize.Height, _scrollOwner?.ActualHeight ?? 0);
        if (itemCount == 0)
        {
            RecycleContainers([]);
            UpdateScrollMetrics(0, 0);
            return new Size(_viewportWidth, _viewportHeight);
        }

        RealizeContainer(0);
        if (OwnerGenerator?.ContainerFromIndex(0) is not UIElement firstContainer)
            return new Size(_viewportWidth, _viewportHeight);

        firstContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _itemWidth = firstContainer.DesiredSize.Width;
        _itemHeight = firstContainer.DesiredSize.Height;
        if (_itemHeight <= 0 || !double.IsFinite(_itemHeight))
            return new Size(_viewportWidth, _viewportHeight);

        UpdateScrollMetrics(_itemWidth, _itemHeight * itemCount);
        var (firstVisible, lastVisible) = GetRealizationRange(_verticalOffset, itemCount);
        var neededIndices = new HashSet<int> { 0 };
        for (var index = firstVisible; index <= lastVisible; index++)
            neededIndices.Add(index);

        RecycleContainers(neededIndices);
        for (var index = firstVisible; index <= lastVisible; index++)
            RealizeContainer(index);

        foreach (UIElement child in InternalChildren)
            child.Measure(new Size(double.PositiveInfinity, _itemHeight));

        return new Size(_viewportWidth, _viewportHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var left = Math.Max(0, (finalSize.Width - _itemWidth) / 2);
        _offsetTransform.X = -_horizontalOffset;
        _offsetTransform.Y = -_verticalOffset;
        foreach (UIElement child in InternalChildren)
        {
            var index = OwnerGenerator?.IndexFromContainer(child) ?? -1;
            if (index < 0)
                continue;

            EnsureOffsetTransform(child);
            var top = index * _itemHeight;
            child.Arrange(new Rect(left, top, _itemWidth, _itemHeight));
        }

        return finalSize;
    }

    public void LineUp() => SetVerticalOffset(_verticalOffset - LineScrollAmount);
    public void LineDown() => SetVerticalOffset(_verticalOffset + LineScrollAmount);
    public void LineLeft() => SetHorizontalOffset(_horizontalOffset - LineScrollAmount);
    public void LineRight() => SetHorizontalOffset(_horizontalOffset + LineScrollAmount);
    public void PageUp() => SetVerticalOffset(_verticalOffset - _viewportHeight);
    public void PageDown() => SetVerticalOffset(_verticalOffset + _viewportHeight);
    public void PageLeft() => SetHorizontalOffset(_horizontalOffset - _viewportWidth);
    public void PageRight() => SetHorizontalOffset(_horizontalOffset + _viewportWidth);
    public void MouseWheelUp() => SetVerticalOffset(_verticalOffset - LineScrollAmount);
    public void MouseWheelDown() => SetVerticalOffset(_verticalOffset + LineScrollAmount);
    public void MouseWheelLeft() => SetHorizontalOffset(_horizontalOffset - LineScrollAmount);
    public void MouseWheelRight() => SetHorizontalOffset(_horizontalOffset + LineScrollAmount);

    public void SetHorizontalOffset(double offset)
    {
        if (!_canHorizontallyScroll || !double.IsFinite(offset))
            return;

        var next = Math.Clamp(offset, 0, Math.Max(0, _extentWidth - _viewportWidth));
        if (Math.Abs(next - _horizontalOffset) < 0.01)
            return;

        _horizontalOffset = next;
        _offsetTransform.X = -_horizontalOffset;
        _scrollOwner?.InvalidateScrollInfo();
    }

    public void SetVerticalOffset(double offset)
    {
        if (!_canVerticallyScroll || !double.IsFinite(offset))
            return;

        var next = Math.Clamp(offset, 0, Math.Max(0, _extentHeight - _viewportHeight));
        if (Math.Abs(next - _verticalOffset) < 0.01)
            return;

        var itemCount = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
        var previousRange = GetRealizationRange(_verticalOffset, itemCount);
        _verticalOffset = next;
        _offsetTransform.Y = -_verticalOffset;
        if (previousRange != GetRealizationRange(_verticalOffset, itemCount))
            InvalidateMeasure();

        _scrollOwner?.InvalidateScrollInfo();
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        DependencyObject? current = visual;
        while (current is not null)
        {
            var index = OwnerGenerator?.IndexFromContainer(current) ?? -1;
            if (index >= 0)
            {
                var top = index * _itemHeight;
                if (top < _verticalOffset)
                    SetVerticalOffset(top);
                else if (top + _itemHeight > _verticalOffset + _viewportHeight)
                    SetVerticalOffset(top + _itemHeight - _viewportHeight);
                return rectangle;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return Rect.Empty;
    }

    private static double GetViewportDimension(double available, double fallback) =>
        double.IsFinite(available) ? Math.Max(0, available) : Math.Max(0, fallback);

    private (int First, int Last) GetRealizationRange(double offset, int itemCount)
    {
        if (itemCount == 0 || _itemHeight <= 0 || !double.IsFinite(_itemHeight))
            return (0, itemCount - 1);

        return (
            Math.Max(0, (int)Math.Floor(offset / _itemHeight) - 1),
            Math.Min(itemCount - 1, (int)Math.Ceiling((offset + _viewportHeight) / _itemHeight) + 1));
    }

    private void UpdateScrollMetrics(double extentWidth, double extentHeight)
    {
        var nextWidth = Math.Max(_viewportWidth, extentWidth);
        var nextHeight = Math.Max(_viewportHeight, extentHeight);
        var changed = Math.Abs(_extentWidth - nextWidth) > 0.01
            || Math.Abs(_extentHeight - nextHeight) > 0.01;
        _extentWidth = nextWidth;
        _extentHeight = nextHeight;
        _horizontalOffset = Math.Clamp(_horizontalOffset, 0, Math.Max(0, _extentWidth - _viewportWidth));
        _verticalOffset = Math.Clamp(_verticalOffset, 0, Math.Max(0, _extentHeight - _viewportHeight));
        _offsetTransform.X = -_horizontalOffset;
        _offsetTransform.Y = -_verticalOffset;
        if (changed)
            _scrollOwner?.InvalidateScrollInfo();
    }

    private void EnsureOffsetTransform(UIElement child)
    {
        if (child.RenderTransform is TransformGroup existingGroup
            && existingGroup.Children.Contains(_offsetTransform))
        {
            return;
        }

        var transformGroup = new TransformGroup();
        if (child.RenderTransform is { } existingTransform
            && !ReferenceEquals(existingTransform, Transform.Identity))
        {
            transformGroup.Children.Add(existingTransform);
        }

        transformGroup.Children.Add(_offsetTransform);
        child.RenderTransform = transformGroup;
    }

    private void RealizeContainer(int index)
    {
        var ownerGenerator = OwnerGenerator;
        if (ownerGenerator is null || ownerGenerator.ContainerFromIndex(index) is not null)
            return;

        var generator = (IItemContainerGenerator)ownerGenerator;
        var position = generator.GeneratorPositionFromIndex(index);
        var childIndex = position.Offset == 0 ? position.Index : position.Index + 1;
        using (generator.StartAt(position, GeneratorDirection.Forward, allowStartAtRealizedItem: true))
        {
            var generated = generator.GenerateNext(out var newlyRealized);
            if (!newlyRealized || generated is not UIElement child)
                return;

            InsertInternalChild(Math.Clamp(childIndex, 0, InternalChildren.Count), child);
            generator.PrepareItemContainer(child);
        }
    }

    private void RecycleContainers(HashSet<int> neededIndices)
    {
        var ownerGenerator = OwnerGenerator;
        if (ownerGenerator is null)
            return;

        var generator = (IItemContainerGenerator)ownerGenerator;
        for (var childIndex = InternalChildren.Count - 1; childIndex >= 0; childIndex--)
        {
            var child = InternalChildren[childIndex];
            var itemIndex = ownerGenerator.IndexFromContainer(child);
            if (itemIndex == 0 || neededIndices.Contains(itemIndex))
                continue;

            if (itemIndex >= 0)
                generator.Remove(generator.GeneratorPositionFromIndex(itemIndex), 1);
            RemoveInternalChildRange(childIndex, 1);
        }
    }
}
