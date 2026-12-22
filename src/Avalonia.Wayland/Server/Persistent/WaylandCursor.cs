using Avalonia.Input;
using Avalonia.SourceGenerator;
using Avalonia.Wayland.Server.Transient;
using NWayland.Protocols.Wayland;
using CursorShape = NWayland.Protocols.CursorShapeV1.WpCursorShapeDeviceV1.ShapeEnum;

namespace Avalonia.Wayland.Server.Persistent;

/// <summary>The surface + hotspot to hand to <c>wl_pointer.set_cursor</c>.</summary>
[DefinitelyNotARecord]
readonly partial struct WaylandCursorImage(WlSurface Surface, int HotspotX, int HotspotY);

/// <summary>
/// Worker-side representation of a pointer cursor. The UI thread only ever holds the generated
/// <c>WaylandCursorProxy</c> wrapper (see <see cref="IWaylandCursor"/>).
/// </summary>
abstract class WaylandCursor : IWaylandCursor
{
    /// <summary>Resolves a compositor shape or cursor image. Two nulls hide the pointer.</summary>
    public abstract (WaylandCursorImage? image, CursorShape? shape) Resolve(WaylandGlobals globals);

    /// <inheritdoc/>
    public abstract void Destroy();
}

/// <summary>A standard cursor drawn by the compositor or loaded from the cursor theme.</summary>
sealed class WaylandStandardCursor(StandardCursorType cursorType) : WaylandCursor
{
    public override (WaylandCursorImage? image, CursorShape? shape) Resolve(WaylandGlobals globals)
        => Resolve(globals, cursorType);

    internal static (WaylandCursorImage? image, CursorShape? shape) Resolve(
        WaylandGlobals globals, StandardCursorType type)
    {
        if (type == StandardCursorType.None)
            return default;

        if (globals.CursorShapeManager is { } manager && GetShape(type, manager.Version) is { } shape)
            return (null, shape);

        var cursor = globals.CursorManager.GetCursor(type);
        if (cursor is null && globals.CursorShapeManager != null)
            return (null, CursorShape.Default);

        cursor ??= globals.CursorManager.GetCursor(StandardCursorType.Arrow);
        return cursor is { } c
            ? (new WaylandCursorImage(c.Surface, c.HotspotX, c.HotspotY), null)
            : default;
    }

    private static CursorShape? GetShape(StandardCursorType type, int version) => type switch
    {
        StandardCursorType.Arrow => CursorShape.Default,
        StandardCursorType.Ibeam => CursorShape.Text,
        StandardCursorType.Wait => CursorShape.Wait,
        StandardCursorType.Cross => CursorShape.Crosshair,
        StandardCursorType.SizeWestEast => CursorShape.EwResize,
        StandardCursorType.SizeNorthSouth => CursorShape.NsResize,
        StandardCursorType.SizeAll => version >= 2 ? CursorShape.AllResize : CursorShape.AllScroll,
        StandardCursorType.No => CursorShape.NotAllowed,
        StandardCursorType.Hand => CursorShape.Pointer,
        StandardCursorType.AppStarting => CursorShape.Progress,
        StandardCursorType.Help => CursorShape.Help,
        StandardCursorType.TopSide => CursorShape.NResize,
        StandardCursorType.BottomSide => CursorShape.SResize,
        StandardCursorType.LeftSide => CursorShape.WResize,
        StandardCursorType.RightSide => CursorShape.EResize,
        StandardCursorType.TopLeftCorner => CursorShape.NwResize,
        StandardCursorType.TopRightCorner => CursorShape.NeResize,
        StandardCursorType.BottomLeftCorner => CursorShape.SwResize,
        StandardCursorType.BottomRightCorner => CursorShape.SeResize,
        StandardCursorType.DragMove => CursorShape.Grabbing,
        StandardCursorType.DragCopy => CursorShape.Copy,
        StandardCursorType.DragLink => CursorShape.Alias,
        _ => null
    };

    // Nothing to release — the themed surfaces are owned by WaylandCursorManager.
    public override void Destroy()
    {
    }
}
