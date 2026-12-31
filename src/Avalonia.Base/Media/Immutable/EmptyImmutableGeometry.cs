using Avalonia.Platform;
using Avalonia.Rendering.Composition.Drawing;

namespace Avalonia.Media.Immutable;

internal sealed class EmptyImmutableGeometry : IImmutableGeometry, IRenderDataGeometry
{
    public static EmptyImmutableGeometry Instance { get; } = new();

    private EmptyImmutableGeometry()
    {
    }

    public Rect Bounds => default;

    public double ContourLength => 0;

    public Rect GetRenderBounds(IPen? pen) => default;

    public bool FillContains(Point point) => false;

    public bool StrokeContains(IPen? pen, Point point) => false;

    public bool TryGetPointAtDistance(double distance, out Point point)
    {
        point = default;
        return false;
    }

    public bool TryGetPointAndTangentAtDistance(double distance, out Point point, out Point tangent)
    {
        point = default;
        tangent = default;
        return false;
    }

    IGeometryImpl? IRenderDataGeometry.GeometryImpl => null;
}
