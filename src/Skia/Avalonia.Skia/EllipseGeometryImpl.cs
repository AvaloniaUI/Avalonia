using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of a <see cref="Avalonia.Media.EllipseGeometry"/>.
    /// </summary>
    internal class EllipseGeometryImpl : GeometryImpl
    {
        public override Rect Bounds { get; }
        public override SkPath StrokePath { get; }
        public override SkPath FillPath => StrokePath;

        public EllipseGeometryImpl(Rect rect)
        {
            using var builder = new SkPathBuilder();
            builder.AddOval(rect.ToSkRect());

            StrokePath = CachePathBounds(builder.Detach());
            Bounds = rect;
        }
    }
}
