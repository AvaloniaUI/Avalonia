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
    /// <summary>
    /// How the tested geometry relates to the clips around the current operation.
    /// </summary>
    internal enum HitTestClip : byte
    {
        /// <summary>The geometry lies inside every clip.</summary>
        Inside,

        /// <summary>The geometry extends beyond a clip, and only its part inside the clips is tested.</summary>
        Crossing,

        /// <summary>The geometry covers a clip, so it contains everything visible through it.</summary>
        Covering
    }

    internal struct HitTestScope
    {
        public bool SavedLive;
        public bool SavedInvisible;
        public HitTestClip SavedClip;
        public bool RestorePoint;
        public bool RestoreGeometry;
        public Point? SavedPoint;
    }

    internal struct HitTestVisitor : IRenderDataVisitor<HitTestScope>
    {
        public bool StopVisiting { get; private set; }
        public Geometry? CurrentGeometry;
        public Point? CurrentPoint;
        public bool HitFound;

        // False while the tested point or geometry lies outside the current clip.
        public bool Live;

        // True while nothing in the current scope can be seen, wherever it is drawn.
        private bool _invisible;
        private HitTestClip _clip;

        // What the geometry was found to do with the content as a whole.
        private bool _intersectsContent;
        private bool _insideContent;
        private bool _contentExtendsOutside;

        private Stack<Geometry>? _savedGeometries = null;

        public HitTestVisitor()
        {
            StopVisiting = false;
            Live = true;
        }

        public HitTestVisitor(Geometry geometry) : this()
        {
            CurrentGeometry = geometry;
            _savedGeometries = new Stack<Geometry>();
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
            if (result <= IntersectionResult.Empty)
            {
                // The geometry covers the clip, so content it misses is hidden by the clip.
                if (_clip != HitTestClip.Covering)
                    _contentExtendsOutside = true;
                return;
            }

            _intersectsContent = true;
            if (_clip == HitTestClip.Covering)
                return;

            if (result == IntersectionResult.FullyContains && _clip == HitTestClip.Inside)
            {
                // No other operation can change this result.
                _insideContent = true;
                StopVisiting = true;
            }
            else if (result != IntersectionResult.FullyInside)
                _contentExtendsOutside = true;
        }

        // Gets the geometry to test the next operation with, if there is one to test.
        private bool TryGetGeometry([NotNullWhen(true)] out Geometry? geometry)
        {
            geometry = CurrentGeometry;
            if (geometry == null || _invisible)
                return false;

            if (!Live)
            {
                Hit(IntersectionResult.Empty);
                return false;
            }

            return true;
        }

        public void OnDrawLine(IPen? serverPen, IPen? clientPen, Point p1, Point p2)
        {
            if (clientPen == null)
                return;

            if (CurrentPoint is { } point)
            {
                if (Live && HitTestLine(clientPen, p1, p2, point))
                    Hit();
            }
            else if (TryGetGeometry(out var geometry))
                Hit(HitTestLine(clientPen, p1, p2, geometry));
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
            else if (TryGetGeometry(out var geometry))
                Hit(HitTestRectangle(brush, clientPen, rect, geometry));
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
            else if (TryGetGeometry(out var geometry))
                Hit(HitTestEllipse(brush, clientPen, rect, geometry));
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
            else if (TryGetGeometry(out var currentGeometry))
                Hit(HitTestGeometry(brush, clientPen, currentGeometry.PlatformImpl, geometry));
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
            else if (TryGetGeometry(out var geometry))
                Hit(GetIntersectionDetail(glyphRun.Item.Bounds, geometry.Bounds));
        }

        public void OnDrawBitmap(IRef<IBitmapImpl>? bitmap, double opacity, Rect sourceRect, Rect destRect)
        {
            if (CurrentPoint is { } point)
            {
                if (Live && destRect.Contains(point))
                    Hit();
            }
            else if (TryGetGeometry(out var geometry))
                Hit(GetIntersectionDetail(destRect, geometry.Bounds));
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
            else if (TryGetGeometry(out var geometry))
                Hit(operation.HitTest(geometry));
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
            new() { SavedLive = Live, SavedInvisible = _invisible, SavedClip = _clip };

        // Called when the geometry has no part inside a clip.
        private void MissClip()
        {
            // The geometry covers an outer clip, so the two clips do not overlap either.
            if (_clip == HitTestClip.Covering)
                _invisible = true;
            else
                Live = false;
        }

        // Continues with the part of the geometry inside a clip that does not contain all of it.
        private void ClipGeometry(ref HitTestScope scope, Geometry geometry, IGeometryImpl clip)
        {
            if (_clip != HitTestClip.Covering)
            {
                _clip = geometry.PlatformImpl?.GetFillIntersectionResult(clip) == IntersectionResult.FullyInside
                    ? HitTestClip.Covering
                    : HitTestClip.Crossing;
            }

            // Path operations drop a geometry without an area, so such a one is tested as a whole.
            if (geometry.Bounds is { Width: 0 } or { Height: 0 })
                return;

            if (geometry.PlatformImpl?.Intersect(clip) is not { } clipped)
                return;

            if (clipped.Bounds is { Width: 0 } or { Height: 0 })
            {
                _clip = scope.SavedClip;
                MissClip();
                return;
            }

            scope.RestoreGeometry = true;
            _savedGeometries!.Push(geometry);
            CurrentGeometry = new PlatformGeometry(clipped);
        }

        public HitTestScope OnPushClip(RoundedRect clip)
        {
            var scope = SaveScope();

            if (!Live || _invisible)
                return scope;

            if (CurrentPoint is { } point)
                Live = clip.Rect.Contains(point);
            else if (CurrentGeometry is { } geometry)
            {
                switch (GetIntersectionDetail(clip.Rect, geometry.Bounds))
                {
                    case IntersectionResult.Empty:
                        MissClip();
                        break;
                    case IntersectionResult.FullyContains:
                        break;
                    default:
                        if (new RectangleGeometry(clip.Rect).PlatformImpl is { } clipImpl)
                            ClipGeometry(ref scope, geometry, clipImpl);
                        break;
                }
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
            else if (CurrentGeometry is { PlatformImpl: { } currentGeometryImpl } currentGeometry)
            {
                switch (currentGeometryImpl.GetFillIntersectionResult(geometry))
                {
                    case IntersectionResult.Empty:
                        MissClip();
                        break;
                    case IntersectionResult.FullyContains:
                        break;
                    default:
                        ClipGeometry(ref scope, currentGeometry, geometry);
                        break;
                }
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
            _clip = scope.SavedClip;
            if (scope.RestorePoint)
                CurrentPoint = scope.SavedPoint;
            if (scope.RestoreGeometry)
                CurrentGeometry = _savedGeometries!.Pop();
        }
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

    private static IntersectionResult HitTestLine(IPen? clientPen, Point p1, Point p2, Geometry geometry)
    {
        if (clientPen == null)
            return IntersectionResult.NotCalculated;

        return HitTestGeometry(null, clientPen, geometry.PlatformImpl, new LineGeometry(p1, p2).PlatformImpl);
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

    private static IntersectionResult HitTestRectangle(IBrush? brush, IPen? clientPen, RoundedRect rect, Geometry geometry)
    {
        if (rect.IsRounded)
        {
            return HitTestGeometry(brush, clientPen, geometry.PlatformImpl, new RectangleGeometry(rect.Rect, rect.RadiiTopLeft.X, rect.RadiiTopLeft.Y).PlatformImpl);
        }
        else
        {
            return HitTestGeometry(brush, clientPen, geometry.PlatformImpl, new RectangleGeometry(rect.Rect).PlatformImpl);
        }
    }

    private static IntersectionResult HitTestGeometry(IBrush? brush, IPen? clientPen, IGeometryImpl? currentGeometry, IGeometryImpl? targetGeometry)
    {
        if (targetGeometry == null || currentGeometry == null)
            return IntersectionResult.Empty;

        if (brush == null && clientPen != null)
        {
            return currentGeometry.GetFillIntersectionResult(targetGeometry.GetWidenedGeometry(clientPen));
        }
        else if (brush != null)
        {
            if (clientPen != null && clientPen.Thickness > 0)
            {
                var strokeGeometry = targetGeometry.GetWidenedGeometry(clientPen);
                var combined = new CombinedGeometry(new ImmutableGeometry(strokeGeometry), new ImmutableGeometry(targetGeometry));
                if (combined.PlatformImpl is { } impl)
                    return currentGeometry.GetFillIntersectionResult(impl);
            }
            else
            {
                return currentGeometry.GetFillIntersectionResult(targetGeometry);
            }
        }

        return IntersectionResult.Empty;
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

    private static IntersectionResult HitTestEllipse(IBrush? brush, IPen? clientPen, Rect rect, Geometry geometry)
    {
        return HitTestGeometry(brush, clientPen, geometry.PlatformImpl, new EllipseGeometry(rect).PlatformImpl);
    }

    private static bool EllipseContains(double dx, double dy, double radiusX, double radiusY)
    {
        var rx2 = radiusX * radiusX;
        var ry2 = radiusY * radiusY;
        var distance = ry2 * dx * dx + rx2 * dy * dy;
        return distance <= rx2 * ry2;
    }
}
