using System;
using System.Threading;
using Avalonia.Rendering.Composition.HitTesting;

namespace Avalonia.Rendering.Composition;

// Regular hit testing uses the readback of the last rendered frame, so it finds what is on the screen. Pointer-over is
// different: it is displayed by the next frame, and has to match the positions in that frame.
//
// Once the renderer has synchronized its dirty visuals, the UI thread side of the composition tree describes the next
// frame. A visual that has changed since the last rendered frame is tested with these values. The rest of the tree
// is tested with the readback, which can skip a subtree by its bounds.
internal partial class CompositionTarget
{
    private static readonly Func<CompositionVisual, bool> s_isDrawListVisual = static v => v is CompositionDrawListVisual;

    private long _hitTestVersion = 1;
    private long _renderedHitTestVersion;

    /// <summary>
    /// Whether there are changes that aren't rendered yet.
    /// </summary>
    internal bool HasPendingHitTestChanges => Root?.HitTestVersion > Volatile.Read(ref _renderedHitTestVersion);

    /// <summary>
    /// Marks a visual as changed in the frame that is committed next.
    /// </summary>
    internal void InvalidateHitTest(CompositionVisual visual)
    {
        // The ancestors are marked too, so the subtree of an unmarked visual is unchanged. An ancestor that is already
        // marked has marked its own ancestors: they can only be new ones if it got a new parent, which is always
        // marked itself.
        for (var v = visual; v != null && v.HitTestVersion != _hitTestVersion; v = v.Parent)
            v.HitTestVersion = _hitTestVersion;
    }

    /// <summary>
    /// Completes the changes of the frame that is committed now.
    /// </summary>
    /// <returns>The version to pass to <see cref="NotifyHitTestChangesRendered"/>.</returns>
    internal long CommitHitTestChanges() => _hitTestVersion++;

    /// <summary>
    /// Can be called from any thread, once the readback of the frame is written.
    /// </summary>
    internal void NotifyHitTestChangesRendered(long version) => Volatile.Write(ref _renderedHitTestVersion, version);

    /// <summary>
    /// Finds the topmost draw list visual at a point in the frame that is rendered next.
    /// </summary>
    internal CompositionVisual? HitTestNextFrame(Point point, CompositionVisual root,
        Func<CompositionVisual, bool> filter)
    {
        // The version is read first, so the readback can't be older than it
        var renderedVersion = Volatile.Read(ref _renderedHitTestVersion);
        Server.Compositor.Readback.NextRead();

        // The transform of the root is inverted again by the test of the root, like in TryHitTestFirst
        return TryGetNextFrameTransform(root, renderedVersion) is { } transform
            ? HitTestNextFrameCore(root, point.Transform(transform), filter, renderedVersion)
            : null;
    }

    private CompositionVisual? HitTestNextFrameCore(CompositionVisual visual, Point parentPoint,
        Func<CompositionVisual, bool> filter, long renderedVersion)
    {
        if (visual.HitTestVersion <= renderedVersion)
            return HitTestFirstCore<PointCompositionHitTester, Point>(visual, parentPoint, filter,
                s_isDrawListVisual, out _);

        if (!visual.Visible || !filter(visual)
            || TryGetNextFrameTransform(visual, renderedVersion) is not { } transform
            || !transform.TryInvert(out var inverted))
            return null;

        var point = parentPoint.Transform(inverted);
        // Bounds include their edges, but nothing is displayed inside of empty bounds
        if (visual.ClipToBounds && (visual.Size.X <= 0 || visual.Size.Y <= 0
                || !PointCompositionHitTester.ClippedBoundsMatch(visual, point)))
            return null;
        if (visual.Clip is { } clip && !PointCompositionHitTester.ClipMatches(clip, point))
            return null;

        if (visual is CompositionContainerVisual container)
        {
            // A large container finds its unchanged children by their rendered bounds, like the regular hit test
            var indexed = container.Children.Count >= CompositionContainerVisual.HitTestAabbTreeThreshold;
            var unchangedHit = indexed ? HitTestUnchangedChildren(container, point, filter, renderedVersion) : null;
            var unchangedChild = unchangedHit;
            while (unchangedChild != null && unchangedChild.Parent != container)
                unchangedChild = unchangedChild.Parent;

            // Only a changed child above that hit can be hit instead
            for (var i = container.Children.Count - 1; i >= 0; i--)
            {
                var child = container.Children[i];
                if (child == unchangedChild)
                    return unchangedHit;
                if (indexed && child.HitTestVersion <= renderedVersion)
                    continue;
                if (HitTestNextFrameCore(child, point, filter, renderedVersion) is { } hit)
                    return hit;
            }
        }

        return s_isDrawListVisual(visual) && visual.HitTest(point) ? visual : null;
    }

    private CompositionVisual? HitTestUnchangedChildren(CompositionContainerVisual container, Point point,
        Func<CompositionVisual, bool> filter, long renderedVersion)
    {
        // The index has the rendered bounds of the changed children too, which aren't their bounds in the next frame
        container.TryQueryFirstHitTestChild<PointCompositionHitTester, Point>(this, point,
            v => v.HitTestVersion <= renderedVersion && filter(v), s_isDrawListVisual, out var hit, out _);
        return hit;
    }

    private static Matrix? TryGetNextFrameTransform(CompositionVisual visual, long renderedVersion)
    {
        // The render thread computes the transform of a changed visual from the same properties. The exceptions are
        // animated properties and adorners, whose transforms aren't known before they are rendered.
        if (visual.HitTestVersion <= renderedVersion || visual.HasTransformAnimations || visual.AdornedVisual != null)
            return visual.TryGetValidReadback()?.Matrix;

        return MatrixUtils.ComputeTransform(visual.Size, visual.AnchorPoint, visual.CenterPoint, visual.TransformMatrix,
            visual.Scale, visual.RotationAngle, visual.Orientation, visual.Offset + visual.Translation) ?? Matrix.Identity;
    }
}
