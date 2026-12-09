using System.Windows;

namespace Floaty.Services;

public static class ViewerCaptureEvents
{
    public static readonly RoutedEvent CaptureRequestedEvent = EventManager.RegisterRoutedEvent(
        "CaptureRequested",
        RoutingStrategy.Bubble,
        typeof(RoutedEventHandler),
        typeof(ViewerCaptureEvents));
}
