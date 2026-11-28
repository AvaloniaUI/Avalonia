using Avalonia.Platform;
using Avalonia.Win32.WinRT.Composition;

namespace Avalonia.Win32;

/// <summary>
/// An immutable bag with Win32-specific per-frame scene information, published via
/// <see cref="ITopLevelImpl.PlatformSpecificSceneInfo"/> and consumed by render targets
/// on the render thread.
/// </summary>
internal sealed record Win32TopLevelSceneInfo(PlatformThemeVariant ThemeVariant)
{
    public Win32BackdropGeometry BackdropGeometry { get; init; } = Win32BackdropGeometry.Default;
}
