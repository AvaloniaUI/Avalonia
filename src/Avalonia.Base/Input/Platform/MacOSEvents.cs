using System;
using Avalonia.Interactivity;

namespace Avalonia.Input;

/// <summary>
/// Set of macOS specific attached events.
/// </summary>
public static class MacOSEvents
{
    /// <summary>
    /// Defines the SmartMagnify attached event.
    /// </summary>
    /// <remarks>
    /// Occurs when the user performs a smart magnify gesture on a touchpad.
    /// This gesture asks to zoom on the content under the pointer, or to zoom out if it's already zoomed in.
    /// </remarks>
    public static readonly RoutedEvent<PointerEventArgs> SmartMagnifyEvent =
        RoutedEvent.Register<PointerEventArgs>("SmartMagnify", RoutingStrategies.Bubble, typeof(MacOSEvents));

    /// <summary>
    /// Defines the QuickLook attached event.
    /// </summary>
    /// <remarks>
    /// Occurs when the user performs a quick look gesture on a touchpad, asking for a preview of,
    /// or more information about, the content under the pointer.
    /// </remarks>
    public static readonly RoutedEvent<PointerEventArgs> QuickLookEvent =
        RoutedEvent.Register<PointerEventArgs>("QuickLook", RoutingStrategies.Bubble, typeof(MacOSEvents));

    /// <summary>
    /// Adds a handler for the SmartMagnify attached event.
    /// </summary>
    /// <param name="element">The element to add the handler to.</param>
    /// <param name="handler">The handler to add.</param>
    public static void AddSmartMagnifyHandler(
        Interactive element,
        EventHandler<PointerEventArgs> handler)
        => element.AddHandler(SmartMagnifyEvent, handler);

    /// <summary>
    /// Removes a handler for the SmartMagnify attached event.
    /// </summary>
    /// <param name="element">The element to remove the handler from.</param>
    /// <param name="handler">The handler to remove.</param>
    public static void RemoveSmartMagnifyHandler(
        Interactive element,
        EventHandler<PointerEventArgs> handler)
        => element.RemoveHandler(SmartMagnifyEvent, handler);

    /// <summary>
    /// Adds a handler for the QuickLook attached event.
    /// </summary>
    /// <param name="element">The element to add the handler to.</param>
    /// <param name="handler">The handler to add.</param>
    public static void AddQuickLookHandler(
        Interactive element,
        EventHandler<PointerEventArgs> handler)
        => element.AddHandler(QuickLookEvent, handler);

    /// <summary>
    /// Removes a handler for the QuickLook attached event.
    /// </summary>
    /// <param name="element">The element to remove the handler from.</param>
    /// <param name="handler">The handler to remove.</param>
    public static void RemoveQuickLookHandler(
        Interactive element,
        EventHandler<PointerEventArgs> handler)
        => element.RemoveHandler(QuickLookEvent, handler);
}
