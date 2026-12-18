using System.Windows;
using Floaty.ViewModels;

namespace Floaty.Views;

internal static class FloatingToolbarLayout
{
    private const double HorizontalSpacing = 8;

    public static void Update(FrameworkElement floatingToolbar)
    {
        var margin = new Thickness(8);
        var window = Window.GetWindow(floatingToolbar);
        if (window?.DataContext is MainViewModel { CompactMode: true }
            && window.FindName("CompactLeftMenu") is FrameworkElement leftMenu
            && window.FindName("CompactRightMenu") is FrameworkElement rightMenu
            && floatingToolbar.ActualWidth > 0
            && leftMenu.ActualWidth > 0
            && rightMenu.ActualWidth > 0)
        {
            var toolbarBounds = GetBounds(floatingToolbar, window);
            var leftBounds = GetBounds(leftMenu, window);
            var rightBounds = GetBounds(rightMenu, window);
            if (OverlapsHorizontally(toolbarBounds, leftBounds)
                || OverlapsHorizontally(toolbarBounds, rightBounds))
            {
                margin = new Thickness(8, 50, 8, 8);
            }
        }

        if (floatingToolbar.Margin != margin)
            floatingToolbar.Margin = margin;
    }

    private static Rect GetBounds(FrameworkElement element, Window window) =>
        element.TransformToAncestor(window).TransformBounds(
            new Rect(0, 0, element.ActualWidth, element.ActualHeight));

    private static bool OverlapsHorizontally(Rect first, Rect second) =>
        first.Left < second.Right + HorizontalSpacing
        && first.Right > second.Left - HorizontalSpacing;
}
