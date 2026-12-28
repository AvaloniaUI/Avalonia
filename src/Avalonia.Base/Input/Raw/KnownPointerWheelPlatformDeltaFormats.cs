namespace Avalonia.Input.Raw;

/// <summary>
/// Known values of <see cref="PointerWheelPlatformDeltaInfo.Format"/>. Each value identifies the platform that
/// produced a <see cref="PointerWheelPlatformDeltaInfo"/>, and so the meaning of its values. Other platforms can
/// report other formats.
/// </summary>
public static class KnownPointerWheelPlatformDeltaFormats
{
    /// <summary>
    /// Win32 wheel messages, and WinUI pointer wheel events.
    /// </summary>
    public const string Win32 = nameof(Win32);

    /// <summary>
    /// X11 XInput2 scroll valuators and scroll buttons.
    /// </summary>
    public const string X11 = nameof(X11);

    /// <summary>
    /// Wayland <c>wl_pointer</c> axis events.
    /// </summary>
    public const string Wayland = nameof(Wayland);

    /// <summary>
    /// macOS <c>NSEvent</c> scroll wheel events.
    /// </summary>
    public const string MacOS = nameof(MacOS);

    /// <summary>
    /// libinput pointer axis events, used by the Linux framebuffer backend.
    /// </summary>
    public const string LibInput = nameof(LibInput);

    /// <summary>
    /// Browser <c>WheelEvent</c>.
    /// </summary>
    public const string Browser = nameof(Browser);

    /// <summary>
    /// Android scroll motion events.
    /// </summary>
    public const string Android = nameof(Android);

    /// <summary>
    /// iOS scroll pan gestures.
    /// </summary>
    public const string iOS = nameof(iOS);
}
