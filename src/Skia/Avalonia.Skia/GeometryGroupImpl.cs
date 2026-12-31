using System.Collections.Generic;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of a <see cref="Avalonia.Media.GeometryGroup"/>.
    /// </summary>
    internal class GeometryGroupImpl : GeometryImpl
    {
        public GeometryGroupImpl(FillRule fillRule, IReadOnlyList<IGeometryImpl> children)
        {
            var fillType = fillRule == FillRule.NonZero ? SkPathFillType.Winding : SkPathFillType.EvenOdd;
            var count = children.Count;

            SkPath stroke;
            using (var strokeBuilder = new SkPathBuilder(fillType))
            {
                bool requiresFillPass = false;
                for (var i = 0; i < count; ++i)
                {
                    if (children[i] is GeometryImpl geo)
                    {
                        if (geo.StrokePath != null)
                            strokeBuilder.AddPath(geo.StrokePath);
                        if (!ReferenceEquals(geo.StrokePath, geo.FillPath))
                            requiresFillPass = true;
                    }
                }

                // The detached path keeps the builder's fill type.
                stroke = strokeBuilder.Detach();
                StrokePath = CachePathBounds(stroke);

                if (requiresFillPass)
                {
                    using var fillBuilder = new SkPathBuilder(fillType);

                    for (var i = 0; i < count; ++i)
                    {
                        if (children[i] is GeometryImpl { FillPath: { } fillPath })
                            fillBuilder.AddPath(fillPath);
                    }

                    FillPath = CachePathBounds(fillBuilder.Detach());
                }
                else
                    FillPath = stroke;
            }

            Bounds = SKPathHelper.GetTightBounds(stroke).ToAvaloniaRect();
        }

        public override Rect Bounds { get; }
        public override SkPath StrokePath { get; }
        public override SkPath FillPath { get; }
    }
}
