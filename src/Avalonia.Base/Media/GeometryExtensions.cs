using System;

namespace Avalonia.Media;

/// <summary>
/// Extension methods for geometry classes.
/// </summary>
public static class GeometryExtensions
{
    /// <summary>
    /// Converts a geometry to an immutable geometry.
    /// </summary>
    /// <param name="geometry">The geometry.</param>
    /// <returns>
    /// The result of calling <see cref="Geometry.ToImmutable"/> if the geometry is mutable,
    /// otherwise <paramref name="geometry"/>.
    /// </returns>
    public static IImmutableGeometry ToImmutable(this IGeometry geometry)
    {
        _ = geometry ?? throw new ArgumentNullException(nameof(geometry));

        return geometry as IImmutableGeometry ?? ((Geometry)geometry).ToImmutable();
    }
}
