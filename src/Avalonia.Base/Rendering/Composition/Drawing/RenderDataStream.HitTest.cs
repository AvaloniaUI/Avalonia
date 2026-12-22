using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Utilities;

namespace Avalonia.Rendering.Composition.Drawing;

internal partial class RenderDataStream
{
    internal struct HitTestScope
    {
        public bool SavedLive;
        public bool SavedInvisible;
        public bool RestorePoint;
        public bool RestoreGeometry;
        public bool RestoreClip;
        public Point? SavedPoint;
    }

    internal struct HitTestVisitor : IRenderDataVisitor<HitTestScope>
    {
        public bool StopVisiting { get; private set; }
        public Geometry? CurrentGeometry;
        public Point? CurrentPoint;
        public bool HitFound;

        // False while the tested point lies outside the current clip.
        public bool Live;

        // True while nothing in the current scope can be seen, wherever it is drawn.
        private bool _invisible;

        // The area that the clips around the current operation leave visible, in the coordinates of
        // that operation. Only tracked for a geometry. Null while nothing is clipped.
        private ClipArea? _clip;

        // What the geometry was found to do with the content as a whole.
        private bool _intersectsContent;
        private bool _insideContent;
        private bool _contentExtendsOutside;

        private Stack<Geometry>? _savedGeometries = null;
        private Stack<ClipArea?>? _savedClips = null;

        public HitTestVisitor()
        {
            StopVisiting = false;
            Live = true;
        }

        public HitTestVisitor(Geometry geometry) : this()
        {
            CurrentGeometry = geometry;
            _savedGeometries = new Stack<Geometry>();
            _savedClips = new Stack<ClipArea?>();
        }

        public HitTestVisitor(Point point) : this()
        {
            CurrentPoint = point;
        }

        /// <summary>
        /// The relation between the geometry and all visited operations together.
        /// </summary>
        public readonly IntersectionResult HitResult =>
            _insideContent ? IntersectionResult.FullyContains
            : !_intersectsContent ? IntersectionResult.Empty
            : _contentExtendsOutside ? IntersectionResult.Intersects
            : IntersectionResult.FullyInside;

        private void Hit()
        {
            HitFound = true;
            StopVisiting = true;
        }

        private void Hit(IntersectionResult result)
        {
            if (result != IntersectionResult.Empty)
                _intersectsContent = true;

            if (result == IntersectionResult.FullyContains)
            {
                // No other operation can change this result.
                _insideContent = true;
                StopVisiting = true;
            }
            else if (result != IntersectionResult.FullyInside)
                _contentExtendsOutside = true;
        }

        // Gets the geometry to test the next operation with, unless the operation cannot change the
        // result. The bounds of the operation can be larger than what it draws, or empty if unknown.
        private readonly bool TryGetGeometry(Rect operationBounds, [NotNullWhen(true)] out Geometry? geometry)
        {
            geometry = CurrentGeometry;
            if (geometry == null || _invisible)
                return false;

            // Everything visible in a clip that the geometry misses is outside the geometry, which
            // changes nothing once other content is known to be outside.
            if (!_contentExtendsOutside)
                return true;

            var bounds = geometry.Bounds;
            if (_clip is { } clip && !Overlaps(bounds, clip.Bounds))
                return false;

            if (IsFlat(operationBounds))
                return true;

            // Shapes are compared with a tolerance that grows with their size and position.
            var tolerance = Math.Max(bounds.Width, bounds.Height) / 256 + 1e-5 * Math.Max(
                Math.Max(Math.Abs(bounds.X), Math.Abs(bounds.Right)),
                Math.Max(Math.Abs(bounds.Y), Math.Abs(bounds.Bottom)));
            var reach = operationBounds.Inflate(tolerance);

            // Once content lies both inside and outside the geometry, only an operation that contains
            // all of the geometry changes the result.
            return _intersectsContent ? reach.Contains(bounds) : Overlaps(bounds, reach);
        }

        // Compares the geometry with the part of a shape that the clips leave visible. The platform
        // compares shapes at a limited resolution, so it can miss one that is very thin. A shape that is
        // only filled can also be missed because it has nothing to fill, like a line.
        private void HitShape(Geometry geometry, IGeometryImpl? shape, bool onlyFilled = false)
        {
            if (shape == null || (_clip is { } clip && !clip.TryClip(ref shape)))
                return;

            var bounds = shape.Bounds;
            var result = geometry.PlatformImpl?.GetFillIntersectionResult(shape) ?? IntersectionResult.Empty;
            if (result <= IntersectionResult.Empty)
            {
                if (IsFlat(bounds))
                    return;
                result = Encloses(geometry, bounds) ? IntersectionResult.FullyInside : IntersectionResult.Empty;

                if (result == IntersectionResult.Empty && _contentExtendsOutside)
                    return;
                if (onlyFilled && !HasFill(shape, bounds))
                    return;
            }

            Hit(result);
        }

        // Like HitShape, for content that is only known by its bounds.
        private void HitBounds(Geometry geometry, Rect bounds)
        {
            if (_clip is { } clip)
            {
                if (clip.Geometry != null && !IsFlat(geometry.Bounds))
                {
                    HitShape(geometry, new RectangleGeometry(bounds).PlatformImpl);
                    return;
                }

                bounds = clip.Clip(bounds);
            }

            if (!IsFlat(bounds))
                Hit(GetIntersectionDetail(bounds, geometry.Bounds));
        }

        private void HitCustom(Geometry geometry, ICustomDrawOperation operation)
        {
            var visibleBounds = operation.Bounds;
            var hasBounds = !IsFlat(visibleBounds);
            var tested = geometry;
            if (_clip is { } clip)
            {
                visibleBounds = clip.Clip(visibleBounds);
                if (hasBounds && IsFlat(visibleBounds))
                    return;

                // The operation does not know the clip, so it is asked about the visible area only.
                tested = clip.Clip(geometry);
            }

            var result = tested != null ? operation.HitTest(tested) : IntersectionResult.Empty;
            var isCut = !ReferenceEquals(tested, geometry);
            var isEnclosed = hasBounds && Encloses(geometry, visibleBounds);
            if (result <= IntersectionResult.Empty)
            {
                // Operations that do not implement this test answer Empty as well, so the bounds
                // decide whether there is something outside the geometry.
                if (!hasBounds || isEnclosed)
                    return;
                result = IntersectionResult.Empty;
            }
            else if (isEnclosed && (isCut || result != IntersectionResult.FullyContains))
                result = IntersectionResult.FullyInside;
            else if (isCut && result == IntersectionResult.FullyContains)
                result = IntersectionResult.Intersects;

            Hit(result);
        }

        // Comparing a shape with its own bounds uses the full resolution for it.
        private static bool HasFill(IGeometryImpl shape, Rect bounds) =>
            new RectangleGeometry(bounds).PlatformImpl?.GetFillIntersectionResult(shape) > IntersectionResult.Empty;

        // The area a pen can reach around the bounds of an outline, sharp corners included.
        private static Rect InflateByPen(Rect bounds, IPen? pen) =>
            pen == null ? bounds : bounds.Inflate(pen.Thickness / 2 * Math.Max(pen.MiterLimit, 2));

        private static bool Encloses(Geometry geometry, Rect bounds) =>
            new RectangleGeometry(bounds).PlatformImpl is { } impl &&
            geometry.PlatformImpl?.GetFillIntersectionResult(impl) == IntersectionResult.FullyInside;

        public void OnDrawLine(IPen? serverPen, IPen? clientPen, Point p1, Point p2)
        {
            if (clientPen == null)
                return;

            if (CurrentPoint is { } point)
            {
                if (Live && HitTestLine(clientPen, p1, p2, point))
                    Hit();
            }
            else if (TryGetGeometry(InflateByPen(new Rect(p1, p2).Normalize(), clientPen), out var geometry))
                HitShape(geometry, GetDrawnShape(null, clientPen, new LineGeometry(p1, p2).PlatformImpl));
        }

        public void OnDrawRectangle(IBrush? brush, IPen? serverPen, IPen? clientPen, RoundedRect rect,
            BoxShadows boxShadows)
        {
            if (brush == null && clientPen == null)
                return;

            if (CurrentPoint is { } point)
            {
                if (Live && HitTestRectangle(brush, clientPen, rect, point))
                    Hit();
            }
            else if (TryGetGeometry(InflateByPen(rect.Rect, clientPen), out var geometry))
                HitShape(geometry, GetDrawnShape(brush, clientPen, CreateRectangle(rect).PlatformImpl));
        }

        public void OnDrawEllipse(IBrush? brush, IPen? serverPen, IPen? clientPen, Rect rect)
        {
            if (brush == null && clientPen == null)
                return;

            if (CurrentPoint is { } point)
            {
                if (Live && HitTestEllipse(brush, clientPen, rect, point))
                    Hit();
            }
            else if (TryGetGeometry(InflateByPen(rect, clientPen), out var geometry))
                HitShape(geometry, GetDrawnShape(brush, clientPen, new EllipseGeometry(rect).PlatformImpl));
        }

        public void OnDrawGeometry(IBrush? brush, IPen? serverPen, IPen? clientPen, IGeometryImpl? geometry)
        {
            if (geometry == null || (brush == null && clientPen == null))
                return;

            if (CurrentPoint is { } point)
            {
                if (Live &&
                    ((brush != null && geometry.FillContains(point)) ||
                     (clientPen != null && geometry.StrokeContains(clientPen, point))))
                    Hit();
            }
            else if (TryGetGeometry(InflateByPen(geometry.Bounds, clientPen), out var currentGeometry))
                HitShape(currentGeometry, GetDrawnShape(brush, clientPen, geometry),
                    onlyFilled: clientPen is not { Thickness: > 0 });
        }

        public void OnDrawGlyphRun(IBrush? brush, IRef<IGlyphRunImpl>? glyphRun)
        {
            if (glyphRun == null)
                return;

            if (CurrentPoint is { } point)
            {
                if (Live && glyphRun.Item.Bounds.ContainsExclusive(point))
                    Hit();
            }
            else if (TryGetGeometry(glyphRun.Item.Bounds, out var geometry))
                HitBounds(geometry, glyphRun.Item.Bounds);
        }

        public void OnDrawBitmap(IRef<IBitmapImpl>? bitmap, double opacity, Rect sourceRect, Rect destRect)
        {
            if (CurrentPoint is { } point)
            {
                if (Live && destRect.Contains(point))
                    Hit();
            }
            else if (TryGetGeometry(destRect, out var geometry))
                HitBounds(geometry, destRect);
        }

        public void OnDrawCustom(ICustomDrawOperation? operation)
        {
            if (operation == null)
                return;

            if (CurrentPoint is { } point)
            {
                if (Live && operation.HitTest(point))
                    Hit();
            }
            else if (TryGetGeometry(operation.Bounds, out var geometry))
                HitCustom(geometry, operation);
        }

        private IntersectionResult GetIntersectionDetail(Rect firstRect, Rect secondRect)
        {
            if (firstRect.Contains(secondRect))
                return IntersectionResult.FullyContains;

            if (secondRect.Contains(firstRect))
                return IntersectionResult.FullyInside;

            if (firstRect.Intersects(secondRect))
                return IntersectionResult.Intersects;

            return IntersectionResult.Empty;
        }

        public void OnDrawRecording(ServerCompositionRenderData? server, CompositionRenderData? client,
            IRef<RecordedStream>? recorded, Matrix transform)
        {
            // The child is walked by this visitor, as if its operations were recorded here, so that
            // the result covers them together with the operations around the child.
            var scope = OnPushTransform(transform);

            // Hit testing is a client-side query, so compositor-bound children
            // answer from their client data.
            if (client != null)
                client.VisitClient<HitTestVisitor, HitTestScope>(ref this);
            else
                recorded?.Item.Stream.Visit<HitTestVisitor, HitTestScope>(ref this, useClientResources: true);

            OnPop(scope);
        }

        private readonly HitTestScope SaveScope() =>
            new() { SavedLive = Live, SavedInvisible = _invisible };

        private void SetClip(ref HitTestScope scope, ClipArea clip)
        {
            scope.RestoreClip = true;
            _savedClips!.Push(_clip);
            _clip = clip;
            _invisible = IsFlat(clip.Bounds);
        }

        public HitTestScope OnPushClip(RoundedRect clip)
        {
            var scope = SaveScope();

            if (!Live || _invisible)
                return scope;

            if (CurrentPoint is { } point)
                Live = clip.Rect.Contains(point);
            else if (CurrentGeometry != null)
            {
                var rect = LimitClip(clip.Rect);
                SetClip(ref scope, _clip is { } outer ? outer.Intersect(rect) : new ClipArea(rect));
            }

            return scope;
        }

        public HitTestScope OnPushGeometryClip(IGeometryImpl? geometry)
        {
            var scope = SaveScope();

            if (!Live || _invisible || geometry == null)
                return scope;

            if (CurrentPoint is { } point)
                Live = geometry.FillContains(point);
            else if (CurrentGeometry != null)
            {
                if (_clip is not { } outer)
                    SetClip(ref scope, new ClipArea(geometry));
                else if (outer.TryClip(ref geometry))
                    SetClip(ref scope, new ClipArea(geometry));
                else
                    _invisible = true;
            }

            return scope;
        }

        public HitTestScope OnPushOpacity(double opacity) => SaveScope();

        public HitTestScope OnPushOpacityMask(IBrush? brush, Rect bounds) => SaveScope();

        public HitTestScope OnPushTransform(Matrix matrix)
        {
            var scope = SaveScope();
            if (!Live || _invisible || matrix.IsIdentity)
                return scope;

            if (!matrix.TryInvert(out var inverted))
            {
                Live = false;
                _invisible = true;
                return scope;
            }

            if (CurrentPoint is { } point)
            {
                scope.RestorePoint = true;
                scope.SavedPoint = point;
                CurrentPoint = point.Transform(inverted);
            }
            else if (CurrentGeometry is { } geometry)
            {
                scope.RestoreGeometry = true;
                _savedGeometries!.Push(geometry);
                CurrentGeometry = geometry.Clone();
                // Not every geometry copies its transform when it is cloned.
                CurrentGeometry.Transform =
                    new MatrixTransform((geometry.Transform?.Value ?? Matrix.Identity) * inverted);
                if (_clip is { } clip)
                    SetClip(ref scope, clip.Transform(inverted));
            }

            return scope;
        }

        public HitTestScope OnPushRenderOptions(RenderOptions options) => SaveScope();

        public HitTestScope OnPushTextOptions(TextOptions options) => SaveScope();

        public HitTestScope OnPushEffect(IEffect? effect, Rect bounds) => SaveScope();

        public void OnPop(in HitTestScope scope)
        {
            Live = scope.SavedLive;
            _invisible = scope.SavedInvisible;
            if (scope.RestorePoint)
                CurrentPoint = scope.SavedPoint;
            if (scope.RestoreGeometry)
                CurrentGeometry = _savedGeometries!.Pop();
            if (scope.RestoreClip)
                _clip = _savedClips!.Pop();
        }
    }

    /// <summary>
    /// The visible area inside a set of clips: a rectangle, or a geometry when the clips do not
    /// combine to a rectangle.
    /// </summary>
    private readonly struct ClipArea
    {
        public ClipArea(Rect rect) => Bounds = rect;

        public ClipArea(IGeometryImpl geometry)
        {
            Geometry = geometry;
            Bounds = geometry.Bounds;
        }

        public Rect Bounds { get; }

        public IGeometryImpl? Geometry { get; }

        private IGeometryImpl? PlatformImpl => Geometry ?? new RectangleGeometry(Bounds).PlatformImpl;

        public ClipArea Intersect(Rect rect)
        {
            if (Geometry == null)
                return new ClipArea(Bounds.Intersect(rect));
            if (rect.Contains(Bounds))
                return this;
            return new RectangleGeometry(rect).PlatformImpl is { } impl && Geometry.Intersect(impl) is { } clipped
                ? new ClipArea(clipped)
                : new ClipArea(Bounds.Intersect(rect));
        }

        public ClipArea Transform(Matrix matrix)
        {
            if (Geometry == null && matrix is { M12: 0, M13: 0, M21: 0, M23: 0, M33: 1 })
                return new ClipArea(Bounds.TransformToAABB(matrix));
            return PlatformImpl?.WithTransform(matrix) is { } transformed
                ? new ClipArea(transformed)
                : new ClipArea(Bounds.TransformToAABB(matrix));
        }

        /// <summary>
        /// Cuts a shape to this area. Returns false if none of it is visible.
        /// </summary>
        public bool TryClip(ref IGeometryImpl shape)
        {
            var bounds = shape.Bounds;
            if (!Overlaps(bounds, Bounds))
                return false;

            if (Contains(shape, bounds) || PlatformImpl is not { } impl || shape.Intersect(impl) is not { } clipped)
                return true;

            if (IsFlat(clipped.Bounds) && !IsFlat(bounds))
                return false;

            shape = clipped;
            return true;
        }

        /// <summary>
        /// Gets the bounds of the visible part of a rectangle, which are empty if it is hidden.
        /// </summary>
        public Rect Clip(Rect rect)
        {
            if (Geometry == null || IsFlat(rect))
                return Bounds.Intersect(rect);
            return new RectangleGeometry(rect).PlatformImpl is { } shape && TryClip(ref shape)
                ? shape.Bounds
                : default;
        }

        /// <summary>
        /// Gets the part of a tested geometry inside this area, the geometry itself if it is not cut,
        /// or null if nothing of it is inside.
        /// </summary>
        public Geometry? Clip(Geometry geometry)
        {
            if (geometry.PlatformImpl is not { } shape)
                return geometry;

            var bounds = shape.Bounds;
            if (IsFlat(bounds))
            {
                // Path operations drop a geometry without an area, so its bounds are cut instead.
                if (!Overlaps(bounds, Bounds))
                    return null;
                if (Bounds.Contains(bounds))
                    return geometry;
                return new LineGeometry(
                    new Point(Math.Max(bounds.X, Bounds.X), Math.Max(bounds.Y, Bounds.Y)),
                    new Point(Math.Min(bounds.Right, Bounds.Right), Math.Min(bounds.Bottom, Bounds.Bottom)));
            }

            if (!TryClip(ref shape))
                return null;
            return ReferenceEquals(shape, geometry.PlatformImpl) ? geometry : new PlatformGeometry(shape);
        }

        private bool Contains(IGeometryImpl shape, Rect bounds) => Geometry == null
            ? Bounds.Contains(bounds)
            : Geometry.GetFillIntersectionResult(shape) == IntersectionResult.FullyInside;
    }

    // Transforming an infinite rectangle gives one without usable bounds, so a clip that is open on a
    // side ends far outside any content instead.
    private static Rect LimitClip(Rect rect)
    {
        const double limit = 1e9;
        var left = double.IsNegativeInfinity(rect.X) ? -limit : rect.X;
        var top = double.IsNegativeInfinity(rect.Y) ? -limit : rect.Y;
        var right = double.IsPositiveInfinity(rect.Width) ? limit : rect.Right;
        var bottom = double.IsPositiveInfinity(rect.Height) ? limit : rect.Bottom;
        return new Rect(left, top, right - left, bottom - top);
    }

    private static bool IsFlat(Rect rect) => !(rect is { Width: > 0, Height: > 0 });

    /// <summary>
    /// Whether two rectangles share an area. One without a width or height has none to share, so it
    /// only has to touch the other.
    /// </summary>
    private static bool Overlaps(Rect a, Rect b)
    {
        return Overlap(Math.Max(a.X, b.X), Math.Min(a.Right, b.Right), a.Width, b.Width) &&
               Overlap(Math.Max(a.Y, b.Y), Math.Min(a.Bottom, b.Bottom), a.Height, b.Height);

        static bool Overlap(double start, double end, double sizeA, double sizeB) =>
            start < end || (start == end && (sizeA == 0 || sizeB == 0));
    }

    public bool HitTest(Point point)
    {
        var visitor = new HitTestVisitor(point);
        Visit<HitTestVisitor, HitTestScope>(ref visitor, useClientResources: true);
        return visitor.HitFound;
    }

    public IntersectionResult HitTest(Geometry geometry)
    {
        var visitor = new HitTestVisitor(geometry);
        Visit<HitTestVisitor, HitTestScope>(ref visitor, useClientResources: true);
        return visitor.HitResult;
    }

    private static bool HitTestLine(IPen? clientPen, Point p1, Point p2, Point p)
    {
        if (clientPen == null)
            return false;

        var halfThickness = clientPen.Thickness / 2;
        var minX = Math.Min(p1.X, p2.X) - halfThickness;
        var maxX = Math.Max(p1.X, p2.X) + halfThickness;
        var minY = Math.Min(p1.Y, p2.Y) - halfThickness;
        var maxY = Math.Max(p1.Y, p2.Y) + halfThickness;

        if (p.X < minX || p.X > maxX || p.Y < minY || p.Y > maxY)
            return false;

        Vector ap = p - p1;
        var dot1 = Vector.Dot(p2 - p1, ap);
        if (dot1 < 0)
            return ap.Length <= halfThickness;

        Vector bp = p - p2;
        var dot2 = Vector.Dot(p1 - p2, bp);
        if (dot2 < 0)
            return bp.Length <= halfThickness;

        var bXaX = p2.X - p1.X;
        var bYaY = p2.Y - p1.Y;
        var distance = (bXaX * (p.Y - p1.Y) - bYaY * (p.X - p1.X)) /
                       Math.Sqrt(bXaX * bXaX + bYaY * bYaY);
        return Math.Abs(distance) <= halfThickness;
    }

    private static bool HitTestRectangle(IBrush? brush, IPen? clientPen, RoundedRect rect, Point p)
    {
        var strokeThicknessAdjustment = (clientPen?.Thickness / 2) ?? 0;

        if (rect.IsRounded)
        {
            var outer = rect.Inflate(strokeThicknessAdjustment, strokeThicknessAdjustment);
            if (outer.ContainsExclusive(p))
            {
                if (brush != null)
                    return true;

                var inner = rect.Deflate(strokeThicknessAdjustment, strokeThicknessAdjustment);
                return !inner.ContainsExclusive(p);
            }
        }
        else
        {
            var outer = rect.Rect.Inflate(strokeThicknessAdjustment);
            if (outer.ContainsExclusive(p))
            {
                if (brush != null)
                    return true;

                var inner = rect.Rect.Deflate(strokeThicknessAdjustment);
                return !inner.ContainsExclusive(p);
            }
        }

        return false;
    }

    private static RectangleGeometry CreateRectangle(RoundedRect rect) => rect.IsRounded
        ? new RectangleGeometry(rect.Rect, rect.RadiiTopLeft.X, rect.RadiiTopLeft.Y)
        : new RectangleGeometry(rect.Rect);

    // Gets the area that filling and stroking a geometry covers.
    private static IGeometryImpl? GetDrawnShape(IBrush? brush, IPen? clientPen, IGeometryImpl? geometry)
    {
        if (geometry == null)
            return null;

        if (brush == null)
            return clientPen != null ? geometry.GetWidenedGeometry(clientPen) : null;

        if (clientPen is not { Thickness: > 0 })
            return geometry;

        return new CombinedGeometry(
            new ImmutableGeometry(geometry.GetWidenedGeometry(clientPen)),
            new ImmutableGeometry(geometry)).PlatformImpl;
    }

    private static bool HitTestEllipse(IBrush? brush, IPen? clientPen, Rect rect, Point p)
    {
        var center = rect.Center;
        var strokeThickness = clientPen?.Thickness ?? 0;

        var rx = rect.Width / 2 + strokeThickness / 2;
        var ry = rect.Height / 2 + strokeThickness / 2;

        var dx = p.X - center.X;
        var dy = p.Y - center.Y;

        if (Math.Abs(dx) > rx || Math.Abs(dy) > ry)
            return false;

        if (brush != null)
            return EllipseContains(dx, dy, rx, ry);

        if (strokeThickness > 0)
        {
            var inStroke = EllipseContains(dx, dy, rx, ry);

            rx = rect.Width / 2 - strokeThickness / 2;
            ry = rect.Height / 2 - strokeThickness / 2;

            var inInner = EllipseContains(dx, dy, rx, ry);

            return inStroke && !inInner;
        }

        return false;
    }

    private static bool EllipseContains(double dx, double dy, double radiusX, double radiusY)
    {
        var rx2 = radiusX * radiusX;
        var ry2 = radiusY * radiusY;
        var distance = ry2 * dx * dx + rx2 * dy * dy;
        return distance <= rx2 * ry2;
    }
}
