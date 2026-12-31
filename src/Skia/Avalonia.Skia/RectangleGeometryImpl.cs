using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of a <see cref="Avalonia.Media.RectangleGeometry"/>.
    /// </summary>
    internal class RectangleGeometryImpl : GeometryImpl
    {
        public override Rect Bounds { get; }
        public override SkPath StrokePath { get; }
        public override SkPath? FillPath => StrokePath;

        public RectangleGeometryImpl(Rect rect)
        {
            using var builder = new SkPathBuilder();
            builder.AddRect(rect.ToSkRect());

            StrokePath = CachePathBounds(builder.Detach());
            Bounds = rect;
        }
    }
}
