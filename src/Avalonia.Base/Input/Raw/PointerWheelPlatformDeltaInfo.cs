namespace Avalonia.Input.Raw;

/// <summary>
/// Contains the delta of a wheel event exactly as it was reported by the platform.
/// </summary>
/// <remarks>
/// This information is meant for platform-specific code only: the sign of <see cref="Value"/> isn't comparable
/// between platforms, and a platform can report several units. Use <see cref="PointerWheelEventArgs.Delta"/>
/// for a platform-independent delta.
/// </remarks>
/// <param name="Format">The platform that produced the value, usually one of <see cref="KnownPointerWheelPlatformDeltaFormats"/>.</param>
/// <param name="Value">The raw delta reported by the platform, unmodified.</param>
/// <param name="Unit">The unit of <paramref name="Value"/>.</param>
public readonly record struct PointerWheelPlatformDeltaInfo(
    string Format,
    Vector Value,
    PointerWheelPlatformDeltaUnit Unit);
