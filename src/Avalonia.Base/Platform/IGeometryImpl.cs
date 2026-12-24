using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Metadata;
using Avalonia.Rendering.Composition.Drawing;

namespace Avalonia.Platform
{
    /// <summary>
    /// Defines the platform-specific interface for a <see cref="Geometry"/>.
    /// </summary>
    [Unstable]
    public interface IGeometryImpl : IImmutableGeometry, IRenderDataGeometry
    {
        IGeometryImpl IRenderDataGeometry.GeometryImpl => this;

        Rect IGeometry.Bounds => Bounds;

        double IGeometry.ContourLength => ContourLength;

        Rect IGeometry.GetRenderBounds(IPen? pen) => GetRenderBounds(pen);

        bool IGeometry.FillContains(Point point) => FillContains(point);

        bool IGeometry.StrokeContains(IPen? pen, Point point) => StrokeContains(pen, point);

        bool IGeometry.TryGetPointAtDistance(double distance, out Point point)
            => TryGetPointAtDistance(distance, out point);

        bool IGeometry.TryGetPointAndTangentAtDistance(double distance, out Point point, out Point tangent)
            => TryGetPointAndTangentAtDistance(distance, out point, out tangent);

        /// <summary>
        /// Gets the geometry's bounding rectangle.
        /// </summary>
        new Rect Bounds { get; }
        
        /// <summary>
        /// Gets the geometry's total length as if all its contours are placed
        /// in a straight line.
        /// </summary>
        new double ContourLength { get; }

        /// <summary>
        /// Gets the geometry's bounding rectangle with the specified pen.
        /// </summary>
        /// <param name="pen">The pen to use. May be null.</param>
        /// <returns>The bounding rectangle.</returns>
        new Rect GetRenderBounds(IPen? pen);

        /// <summary>
        /// Gets a geometry that is the shape defined by the stroke on the geometry
        /// produced by the specified Pen.
        /// </summary>
        /// <param name="pen">The pen to use.</param>
        /// <returns>The outlined geometry.</returns>
        IGeometryImpl GetWidenedGeometry(IPen pen);

        /// <summary>
        /// Indicates whether the geometry's fill contains the specified point.
        /// </summary>
        /// <param name="point">The point.</param>
        /// <returns><c>true</c> if the geometry contains the point; otherwise, <c>false</c>.</returns>
        new bool FillContains(Point point);

        /// <summary>
        /// Returns a value that describes the intersection between the current geometry and the specified geometry
        /// </summary>
        /// <param name="geometry">The geometry to test for containment.</param>
        /// <returns>The <see cref="IntersectionResult"/> describing the intersection between the geometries</returns>
        IntersectionResult GetFillIntersectionResult(IGeometryImpl geometry);

        /// <summary>
        /// Intersects the geometry with another geometry.
        /// </summary>
        /// <param name="geometry">The other geometry.</param>
        /// <returns>A new <see cref="IGeometryImpl"/> representing the intersection or <c>null</c> when the operation failed.</returns>
        IGeometryImpl? Intersect(IGeometryImpl geometry);

        /// <summary>
        /// Indicates whether the geometry's stroke contains the specified point.
        /// </summary>
        /// <param name="pen">The stroke to use.</param>
        /// <param name="point">The point.</param>
        /// <returns><c>true</c> if the geometry contains the point; otherwise, <c>false</c>.</returns>
        new bool StrokeContains(IPen? pen, Point point);

        /// <summary>
        /// Makes a clone of the geometry with the specified transform.
        /// </summary>
        /// <param name="transform">The transform.</param>
        /// <returns>The cloned geometry.</returns>
        ITransformedGeometryImpl WithTransform(Matrix transform);

        /// <summary>
        /// Attempts to get the corresponding point at the
        /// specified distance
        /// </summary>
        /// <param name="distance">The contour distance to get from.</param>
        /// <param name="point">The point in the specified distance.</param>
        /// <returns>If there's valid point at the specified distance.</returns>
        new bool TryGetPointAtDistance(double distance, out Point point);

        /// <summary>
        /// Attempts to get the corresponding point and
        /// tangent from the specified distance along the
        /// contour of the geometry.
        /// </summary>
        /// <param name="distance">The contour distance to get from.</param>
        /// <param name="point">The point in the specified distance.</param>
        /// <param name="tangent">The tangent in the specified distance.</param>
        /// <returns>If there's valid point and tangent at the specified distance.</returns>
        new bool TryGetPointAndTangentAtDistance(double distance, out Point point, out Point tangent);
        
        /// <summary>
        /// Attempts to get the corresponding path segment
        /// given by the two distances specified.
        /// Imagine it like snipping a part of the current
        /// geometry.
        /// </summary>
        /// <param name="startDistance">The contour distance to start snipping from.</param>
        /// <param name="stopDistance">The contour distance to stop snipping to.</param>
        /// <param name="startOnBeginFigure">If ture, the resulting snipped path will start with a BeginFigure call.</param>
        /// <param name="segmentGeometry">The resulting snipped path.</param>
        /// <returns>If the snipping operation is successful.</returns>
        bool TryGetSegment(double startDistance, double stopDistance, bool startOnBeginFigure,
            [NotNullWhen(true)] out IGeometryImpl? segmentGeometry);
    }
}
