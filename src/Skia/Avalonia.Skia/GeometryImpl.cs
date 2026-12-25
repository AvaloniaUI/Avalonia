using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using SkiaSharp;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of <see cref="IGeometryImpl"/>.
    /// </summary>
    internal abstract class GeometryImpl : IGeometryImpl
    {
        private readonly object _lock = new();
        private PathCache _pathCache;
        private SKPathMeasure? _cachedPathMeasure;

        private SKPathMeasure CachedPathMeasure => _cachedPathMeasure ??= new SKPathMeasure(StrokePath!);

        /// <inheritdoc />
        public abstract Rect Bounds { get; }

        /// <inheritdoc />
        public double ContourLength
        {
            get
            {
                if (StrokePath is null)
                    return 0;

                return CachedPathMeasure.Length;
            }
        }

        public abstract SKPath? StrokePath { get; }
        public abstract SKPath? FillPath { get; }

        [return: NotNullIfNotNull(nameof(path))]
        protected static SKPath? CachePathBounds(SKPath? path)
        {
            // Flush SkiaSharp's pending path builder and initialize Skia's lazy bounds
            // cache before rendering and hit testing share the path.
            _ = path?.Bounds;
            return path;
        }

        /// <inheritdoc />
        public bool FillContains(Point point)
        {
            return PathContainsCore(FillPath, point);
        }

        /// <inheritdoc />
        public bool StrokeContains(IPen? pen, Point point)
        {
            lock (_lock)
            {
                _pathCache.UpdateIfNeeded(StrokePath, pen);

                return PathContainsCore(_pathCache.ExpandedPath, point);
            }
        }

        /// <summary>
        /// Check Skia path if it contains a point.
        /// </summary>
        /// <param name="path">Path to check.</param>
        /// <param name="point">Point.</param>
        /// <returns>True, if point is contained in a path.</returns>
        private static bool PathContainsCore(SKPath? path, Point point)
        {
            return path is not null && path.Contains((float)point.X, (float)point.Y);
        }

        /// <inheritdoc />
        public IGeometryImpl? Intersect(IGeometryImpl geometry)
        {
            var other = geometry as GeometryImpl;
            if (other == null)
                return null;
            return CombinedGeometryImpl.TryCreate(GeometryCombineMode.Intersect, this, other);
        }

        /// <inheritdoc />
        public Rect GetRenderBounds(IPen? pen)
        {
            lock (_lock)
            {
                _pathCache.UpdateIfNeeded(StrokePath, pen);
                var bounds = _pathCache.RenderBounds;
                if (StrokePath != FillPath && FillPath != null)
                    bounds = bounds.Union(FillPath.TightBounds.ToAvaloniaRect());
                return bounds;
            }
        }

        public IGeometryImpl GetWidenedGeometry(IPen pen)
        {
            if (StrokePath is not null && SKPathHelper.CreateStrokedPath(StrokePath, pen) is { } path)
            {
                // The path returned to us by skia here does not have closed figures.
                // Fix that by calling CreateClosedPath.
                var closed = SKPathHelper.CreateClosedPath(path);
                return new SimpleGeometryImpl(closed, closed);
            }
            
            return new SimpleGeometryImpl(new SKPath(), null);
        }

        /// <inheritdoc />
        public ITransformedGeometryImpl WithTransform(Matrix transform)
        {
            return new TransformedGeometryImpl(this, transform);
        }

        /// <inheritdoc />
        public bool TryGetPointAtDistance(double distance, out Point point)
        {
            if (StrokePath is null)
            {
                point = new Point();
                return false;
            }

            var res = CachedPathMeasure.GetPosition((float)distance, out var skPoint);
            point = new Point(skPoint.X, skPoint.Y);
            return res;
        }

        /// <inheritdoc />
        public bool TryGetPointAndTangentAtDistance(double distance, out Point point, out Point tangent)
        {
            if (StrokePath is null)
            {
                point = new Point();
                tangent = new Point();
                return false;
            }

            var res = CachedPathMeasure.GetPositionAndTangent((float)distance, out var skPoint, out var skTangent);
            point = new Point(skPoint.X, skPoint.Y);
            tangent = new Point(skTangent.X, skTangent.Y);
            return res;
        }

        public bool TryGetSegment(double startDistance, double stopDistance, bool startOnBeginFigure,
            [NotNullWhen(true)] out IGeometryImpl? segmentGeometry)
        {
            if (StrokePath is null)
            {
                segmentGeometry = null;
                return false;
            }

            segmentGeometry = null;

            var _skPathSegment = new SKPath();

            var res = CachedPathMeasure.GetSegment((float)startDistance, (float)stopDistance, _skPathSegment, startOnBeginFigure);

            if (res)
            {
                segmentGeometry = new SimpleGeometryImpl(_skPathSegment, null);
            }

            return res;
        }

        /// <inheritdoc />
        public IntersectionResult GetFillIntersectionResult(IGeometryImpl geometry)
        {
            if (geometry is  not GeometryImpl other)
                return IntersectionResult.Empty;

            return ComparePaths(FillPath, other.FillPath);
        }

        private static IntersectionResult ComparePaths(SKPath? path1, SKPath? path2)
        {
            if (path1 == null || path2 == null)
                return IntersectionResult.Empty;

            var bounds1 = path1.TightBounds;
            var bounds2 = path2.TightBounds;
            var shared = SKRect.Intersect(bounds1, bounds2);
            var tolerance = GetTolerance(shared);
            if (!(shared.Width > tolerance && shared.Height > tolerance))
                return IntersectionResult.Empty;

            if (path1.IsRect && path2.IsRect)
            {
                if (Contains(bounds1, bounds2, tolerance, tolerance))
                    return IntersectionResult.FullyInside;
                return Contains(bounds2, bounds1, tolerance, tolerance)
                    ? IntersectionResult.FullyContains
                    : IntersectionResult.Intersects;
            }

            // Regions consist of whole units, so the area shared by both bounds is scaled up to have
            // enough of them, however small the paths are.
            var width = GetRegionSize(shared.Width);
            var height = GetRegionSize(shared.Height);
            var scaleX = width / shared.Width;
            var scaleY = height / shared.Height;
            var matrix = new SKMatrix(scaleX, 0, -shared.Left * scaleX, 0, scaleY, -shared.Top * scaleY, 0, 0, 1);

            using var area = new SKRegion(new SKRectI(0, 0, width, height));
            using var region1 = CreateRegion(path1, matrix, area);
            using var region2 = CreateRegion(path2, matrix, area);

            if (!region1.Intersects(region2))
                return IntersectionResult.Empty;

            // The regions end at the shared area, so they only tell about a path that lies inside it.
            var toleranceX = Math.Max(tolerance, 0.5f / scaleX);
            var toleranceY = Math.Max(tolerance, 0.5f / scaleY);
            if (Contains(bounds1, bounds2, toleranceX, toleranceY) && region1.Contains(region2))
                return IntersectionResult.FullyInside;
            if (Contains(bounds2, bounds1, toleranceX, toleranceY) && region2.Contains(region1))
                return IntersectionResult.FullyContains;
            return IntersectionResult.Intersects;

            static int GetRegionSize(float size) => (int)Math.Clamp(Math.Ceiling(size * 4.0), 256, 4096);

            // Transformed coordinates that should be equal differ by the precision of a float.
            static float GetTolerance(SKRect rect) => 1e-6f * Math.Max(
                Math.Max(Math.Abs(rect.Left), Math.Abs(rect.Right)),
                Math.Max(Math.Abs(rect.Top), Math.Abs(rect.Bottom)));

            static bool Contains(SKRect outer, SKRect inner, float toleranceX, float toleranceY) =>
                inner.Left >= outer.Left - toleranceX && inner.Right <= outer.Right + toleranceX &&
                inner.Top >= outer.Top - toleranceY && inner.Bottom <= outer.Bottom + toleranceY;

            static SKRegion CreateRegion(SKPath path, SKMatrix matrix, SKRegion area)
            {
                using var scaled = path.Clone();
                scaled.Transform(matrix);
                var region = new SKRegion();
                region.SetPath(scaled, area);
                return region;
            }
        }

        private struct PathCache : IDisposable
        {
            private int _penHash;
            private SKPath? _path, _cachedFor;
            private Rect? _renderBounds;
            private static readonly SKPath s_emptyPath = new();

            public Rect RenderBounds => _renderBounds ??= (_path ?? _cachedFor ?? s_emptyPath).TightBounds.ToAvaloniaRect();
            public SKPath ExpandedPath => _path ?? s_emptyPath;

            public void UpdateIfNeeded(SKPath? strokePath, IPen? pen)
            {
                if (PenHelper.GetHashCode(pen, includeBrush: false) is { } penHash &&
                    penHash == _penHash &&
                    strokePath == _cachedFor)
                {
                    // We are up to date
                    return;
                }

                // Keep the previous cache valid if creating the new stroke throws.
                var path = strokePath is not null && pen is not null
                    ? SKPathHelper.CreateStrokedPath(strokePath, pen)
                    : null;
                var oldPath = _path;
                _path = path;
                _renderBounds = null;
                _cachedFor = strokePath;
                _penHash = penHash;
                oldPath?.Dispose();
            }

            public void Dispose()
            {
                _path?.Dispose();
                _path = null;
            }
        }
    }
}
