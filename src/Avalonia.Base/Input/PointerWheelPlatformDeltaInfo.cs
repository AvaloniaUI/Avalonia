namespace Avalonia.Input;

/// <summary>
/// Contains the delta of a wheel event exactly as it was reported by the platform.
/// </summary>
/// <remarks>
/// <para>
/// This information is meant for platform-specific code only: neither the unit nor the sign of
/// <see cref="Value"/> are comparable between platforms. Use <see cref="PointerWheelEventArgs.Delta"/>
/// for a platform-independent delta.
/// </para>
/// <list type="bullet">
/// <item>
/// macOS: <c>NSEvent.scrollingDeltaX/Y</c>. If the mode is 0, the value is in lines.
/// If the mode is 1, <c>hasPreciseScrollingDeltas</c> is true and the value is in points.
/// </item>
/// <item>
/// Windows: the wheel delta of <c>WM_MOUSEWHEEL</c>, <c>WM_MOUSEHWHEEL</c>, <c>WM_POINTERWHEEL</c> or
/// <c>WM_POINTERHWHEEL</c> (a multiple or a fraction of <c>WHEEL_DELTA</c>), on the matching axis. The mode is always 0.
/// </item>
/// <item>
/// X11: with XInput2 scrolling, the change of the scroll valuators, not divided by their increment.
/// With scroll buttons, 1 or -1 on the matching axis. The mode is always 0.
/// </item>
/// <item>Wayland: the sum of the <c>wl_pointer.axis</c> values of the frame. The mode is always 0.</item>
/// <item>
/// Browser: <c>WheelEvent.deltaX/Y</c>. The mode is <c>WheelEvent.deltaMode</c>:
/// 0 if the value is in pixels, 1 if it's in lines, 2 if it's in pages.
/// </item>
/// <item>Android: <c>AXIS_HSCROLL</c> and <c>AXIS_VSCROLL</c>. The mode is always 0.</item>
/// <item>
/// iOS: if the mode is 0, the translation of the scroll pan gesture since the previous event, in points.
/// If the mode is 1, the event belongs to the inertial part of the scroll, which is simulated:
/// the value is the same as <see cref="PointerWheelEventArgs.Delta"/>.
/// </item>
/// <item>
/// Linux framebuffer (libinput): if the mode is 0, the vertical discrete value of a legacy wheel event.
/// If the mode is 1, the vertical v120 scroll value of a high-resolution wheel event.
/// </item>
/// <item>Others: not set, the value and the mode are 0.</item>
/// </list>
/// </remarks>
/// <param name="Value">The raw delta reported by the platform, unmodified.</param>
/// <param name="Mode">A platform-specific value describing how <paramref name="Value"/> should be interpreted.</param>
public readonly record struct PointerWheelPlatformDeltaInfo(Vector Value, int Mode);
