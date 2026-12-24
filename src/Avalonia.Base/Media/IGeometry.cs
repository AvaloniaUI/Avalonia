using System.ComponentModel;
using Avalonia.Metadata;

namespace Avalonia.Media;

/// <summary>
/// Defines a geometric shape.
/// </summary>
[TypeConverter(typeof(GeometryTypeConverter))]
[NotClientImplementable]
public interface IGeometry
{
    /// <summary>
    /// Gets the geometry's bounding rectangle.
    /// </summary>
    Rect Bounds { get; }

    /// <summary>
    /// Gets the geometry's total length as if all its contours are placed
    /// in a straight line.
    /// </summary>
    double ContourLength { get; }

    /// <summary>
    /// Gets the geometry's bounding rectangle with the specified pen.
    /// </summary>
    /// <param name="pen">The pen to use. May be null.</param>
    /// <returns>The bounding rectangle.</returns>
    Rect GetRenderBounds(IPen? pen);

    /// <summary>
    /// Indicates whether the geometry's fill contains the specified point.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <returns><c>true</c> if the geometry contains the point; otherwise, <c>false</c>.</returns>
    bool FillContains(Point point);

    /// <summary>
    /// Indicates whether the geometry's stroke contains the specified point.
    /// </summary>
    /// <param name="pen">The pen to use. May be null.</param>
    /// <param name="point">The point.</param>
    /// <returns><c>true</c> if the geometry contains the point; otherwise, <c>false</c>.</returns>
    bool StrokeContains(IPen? pen, Point point);

    /// <summary>
    /// Attempts to get the corresponding point at the specified distance.
    /// </summary>
    /// <param name="distance">The contour distance to get from.</param>
    /// <param name="point">The point at the specified distance.</param>
    /// <returns><c>true</c> if there is a valid point at the specified distance; otherwise, <c>false</c>.</returns>
    bool TryGetPointAtDistance(double distance, out Point point);

    /// <summary>
    /// Attempts to get the corresponding point and tangent at the specified distance
    /// along the contour of the geometry.
    /// </summary>
    /// <param name="distance">The contour distance to get from.</param>
    /// <param name="point">The point at the specified distance.</param>
    /// <param name="tangent">The tangent at the specified distance.</param>
    /// <returns><c>true</c> if there is a valid point and tangent at the specified distance; otherwise, <c>false</c>.</returns>
    bool TryGetPointAndTangentAtDistance(double distance, out Point point, out Point tangent);
}
