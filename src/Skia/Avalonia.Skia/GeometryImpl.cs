using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of <see cref="IGeometryImpl"/>.
    /// </summary>
    internal abstract class GeometryImpl : IGeometryImpl
    {
        private readonly object _lock = new();
        private PathCache _pathCache;
        private SkPathMeasure? _cachedPathMeasure;

        private SkPathMeasure CachedPathMeasure => _cachedPathMeasure ??= new SkPathMeasure(StrokePath!, false);

        /// <inheritdoc />
        public abstract Rect Bounds { get; }

        /// <inheritdoc />
        public double ContourLength
        {
            get
            {
                if (StrokePath is null)
                    return 0;

                return CachedPathMeasure.GetLength();
            }
        }

        public abstract SkPath? StrokePath { get; }
        public abstract SkPath? FillPath { get; }

        [return: NotNullIfNotNull(nameof(path))]
        protected static SkPath? CachePathBounds(SkPath? path)
        {
            // Initialize Skia's lazy bounds cache before rendering and hit testing share the path.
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
        private static bool PathContainsCore(SkPath? path, Point point)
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
                if (!ReferenceEquals(StrokePath, FillPath) && FillPath != null)
                    bounds = bounds.Union(SKPathHelper.GetTightBounds(FillPath).ToAvaloniaRect());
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
            
            return new SimpleGeometryImpl(new SkPath(), null);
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

            SkPoint skPoint = default, skTangent = default;
            var res = CachedPathMeasure.GetPosTan((float)distance, ref skPoint, ref skTangent);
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

            SkPoint skPoint = default, skTangent = default;
            var res = CachedPathMeasure.GetPosTan((float)distance, ref skPoint, ref skTangent);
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

            using var segmentBuilder = new SkPathBuilder();

            var res = CachedPathMeasure.GetSegment((float)startDistance, (float)stopDistance, segmentBuilder, startOnBeginFigure);

            if (res)
            {
                segmentGeometry = new SimpleGeometryImpl(segmentBuilder.Detach(), null);
            }

            return res;
        }

        /// <inheritdoc />
        public IntersectionResult GetFillIntersectionResult(IGeometryImpl geometry)
        {
            if (geometry is  not GeometryImpl other)
                return IntersectionResult.Empty;

            return HitTestPath(FillPath, other.FillPath);

            static IntersectionResult HitTestPath(SkPath? path1, SkPath? path2)
            {
                if (path1 == null || path2 == null)
                    return IntersectionResult.Empty;

                using var region = CreateRegion(path1);
                using var otherRegion = CreateRegion(path2);

                if (region.Intersects(otherRegion))
                {
                    if (region.Contains(otherRegion))
                        return IntersectionResult.FullyInside;

                    if (otherRegion.Contains(region))
                        return IntersectionResult.FullyContains;
                    return IntersectionResult.Intersects;
                }

                return IntersectionResult.Empty;
            }
        }

        /// <summary>
        /// Creates the region of a path, clipped to its bounds rounded up to whole pixels.
        /// </summary>
        private static SkRegion CreateRegion(SkPath path)
        {
            var bounds = path.Bounds;
            SkIRect clipRect;
            checked
            {
                clipRect = new SkIRect
                {
                    Left = (int)Math.Ceiling(bounds.Left),
                    Top = (int)Math.Ceiling(bounds.Top),
                    Right = (int)Math.Ceiling(bounds.Right),
                    Bottom = (int)Math.Ceiling(bounds.Bottom)
                };
            }

            using var clip = new SkRegion();
            if (clipRect.Left != 0 || clipRect.Top != 0 || clipRect.Right != 0 || clipRect.Bottom != 0)
                clip.SetRect(clipRect);

            var region = new SkRegion();
            region.SetPath(path, clip);
            return region;
        }

        private struct PathCache : IDisposable
        {
            private int _penHash;
            private SkPath? _path, _cachedFor;
            private Rect? _renderBounds;
            private static readonly SkPath s_emptyPath = new();

            public Rect RenderBounds => _renderBounds ??= SKPathHelper.GetTightBounds(_path ?? _cachedFor ?? s_emptyPath).ToAvaloniaRect();
            public SkPath ExpandedPath => _path ?? s_emptyPath;

            public void UpdateIfNeeded(SkPath? strokePath, IPen? pen)
            {
                if (PenHelper.GetHashCode(pen, includeBrush: false) is { } penHash &&
                    penHash == _penHash &&
                    ReferenceEquals(strokePath, _cachedFor))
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
