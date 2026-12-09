using System;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of a <see cref="Avalonia.Media.LineGeometry"/>.
    /// </summary>
    internal class LineGeometryImpl : GeometryImpl
    {
        public override Rect Bounds { get; }
        public override SkPath StrokePath { get; }
        public override SkPath? FillPath => null;

        public LineGeometryImpl(Point p1, Point p2)
        {
            using var builder = new SkPathBuilder();
            builder.MoveTo(p1.ToSkPoint());
            builder.LineTo(p2.ToSkPoint());

            StrokePath = CachePathBounds(builder.Detach());
            Bounds = new Rect(
                new Point(Math.Min(p1.X, p2.X), Math.Min(p1.Y, p2.Y)),
                new Point(Math.Max(p1.X, p2.X), Math.Max(p1.Y, p2.Y)));
        }
    }
}
