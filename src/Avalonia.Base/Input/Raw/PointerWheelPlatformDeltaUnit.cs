namespace Avalonia.Input.Raw;

/// <summary>
/// Describes the unit of the value of a <see cref="PointerWheelPlatformDeltaInfo"/>.
/// </summary>
public enum PointerWheelPlatformDeltaUnit
{
    /// <summary>
    /// The platform doesn't report a raw delta: the value is zero.
    /// </summary>
    None = 0,

    /// <summary>
    /// The value is in lines.
    /// </summary>
    /// <remarks>
    /// macOS: <c>NSEvent.scrollingDeltaX/Y</c> when <c>hasPreciseScrollingDeltas</c> is false.<br/>
    /// Browser: <c>WheelEvent.deltaX/Y</c> with <c>DOM_DELTA_LINE</c>.
    /// </remarks>
    Lines,

    /// <summary>
    /// The value is in device-independent pixels.
    /// </summary>
    /// <remarks>
    /// macOS: <c>NSEvent.scrollingDeltaX/Y</c> when <c>hasPreciseScrollingDeltas</c> is true.<br/>
    /// Wayland: the sum of the <c>wl_pointer.axis</c> values of the frame, when the frame has no
    /// <c>axis_value120</c> or <c>axis_discrete</c> event. This is the case of touchpads and other continuous
    /// sources.<br/>
    /// Browser: <c>WheelEvent.deltaX/Y</c> with <c>DOM_DELTA_PIXEL</c>.<br/>
    /// iOS: the translation of the scroll pan gesture since the previous event.
    /// </remarks>
    Pixels,

    /// <summary>
    /// The value is in pages.
    /// </summary>
    /// <remarks>
    /// Browser: <c>WheelEvent.deltaX/Y</c> with <c>DOM_DELTA_PAGE</c>.
    /// </remarks>
    Pages,

    /// <summary>
    /// The value is in wheel detents.
    /// </summary>
    /// <remarks>
    /// X11: a press of a scroll button (buttons 4 to 7), reported as 1 or -1 on the matching axis.<br/>
    /// Wayland: the sum of the <c>wl_pointer.axis_discrete</c> values of the frame.<br/>
    /// Linux framebuffer (libinput): <c>libinput_event_pointer_get_axis_value_discrete</c>, on the vertical axis.<br/>
    /// Android: the <c>AXIS_HSCROLL</c> and <c>AXIS_VSCROLL</c> values of the motion event.<br/>
    /// iOS: the inertial part of the scroll, which is simulated. The value is the same as
    /// <see cref="PointerWheelEventArgs.Delta"/>.
    /// </remarks>
    Detents,

    /// <summary>
    /// The value is in high-resolution wheel units, where 120 is one wheel detent.
    /// </summary>
    /// <remarks>
    /// Windows: the wheel delta of <c>WM_MOUSEWHEEL</c>, <c>WM_MOUSEHWHEEL</c>, <c>WM_POINTERWHEEL</c> or
    /// <c>WM_POINTERHWHEEL</c>, on the matching axis. With WinUI, <c>PointerPointProperties.MouseWheelDelta</c>.<br/>
    /// Wayland: the sum of the <c>wl_pointer.axis_value120</c> values of the frame.<br/>
    /// Linux framebuffer (libinput): <c>libinput_event_pointer_get_scroll_value_v120</c>, on the vertical axis.
    /// </remarks>
    Value120,

    /// <summary>
    /// The value is in a unit that depends on the input device.
    /// </summary>
    /// <remarks>
    /// X11: the change of the XInput2 scroll valuators, not divided by their increment.
    /// </remarks>
    DeviceUnits
}
