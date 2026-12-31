using System;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    /// <summary>
    /// A Skia implementation of a <see cref="Avalonia.Media.GeometryGroup"/>.
    /// </summary>
    internal class CombinedGeometryImpl : GeometryImpl
    {
        public CombinedGeometryImpl(SkPath? stroke, SkPath? fill)
        {
            StrokePath = CachePathBounds(stroke);
            FillPath = CachePathBounds(fill);

            var bounds = stroke is null ? default : SKPathHelper.GetTightBounds(stroke);

            if (fill != null)
            {
                var fillBounds = SKPathHelper.GetTightBounds(fill);
                bounds = new SkRect
                {
                    Left = Math.Min(bounds.Left, fillBounds.Left),
                    Top = Math.Min(bounds.Top, fillBounds.Top),
                    Right = Math.Max(bounds.Right, fillBounds.Right),
                    Bottom = Math.Max(bounds.Bottom, fillBounds.Bottom)
                };
            }

            Bounds = bounds.ToAvaloniaRect();
        }

        public static CombinedGeometryImpl ForceCreate(GeometryCombineMode combineMode, IGeometryImpl g1, IGeometryImpl g2)
        {
            if (g1 is GeometryImpl i1
                && g2 is GeometryImpl i2
                && TryCreate(combineMode, i1, i2) is { } result)
                return result;

            return new(null, null);
        }

        public static CombinedGeometryImpl? TryCreate(GeometryCombineMode combineMode, GeometryImpl g1, GeometryImpl g2)
        {
            var op = combineMode switch
            {
                GeometryCombineMode.Intersect => SkPathOp.Intersect,
                GeometryCombineMode.Xor => SkPathOp.XOR,
                GeometryCombineMode.Exclude => SkPathOp.Difference,
                _ => SkPathOp.Union
            };

            var stroke =
                g1.StrokePath != null && g2.StrokePath != null
                    ? SkPathOps.Op(g1.StrokePath, g2.StrokePath, op)
                    : null;

            SkPath? fill = null;
            if (g1.FillPath != null && g2.FillPath != null)
            {
                // Reuse stroke if fill paths are the same
                if (ReferenceEquals(g1.FillPath, g1.StrokePath) && ReferenceEquals(g2.FillPath, g2.StrokePath))
                    fill = stroke;
                else
                    fill = SkPathOps.Op(g1.FillPath, g2.FillPath, op);
            }

            if (stroke is null && fill is null)
                return null;
            return new CombinedGeometryImpl(stroke, fill);
        }

        public override Rect Bounds { get; }
        public override SkPath? StrokePath { get; }
        public override SkPath? FillPath { get; }
    }
}
