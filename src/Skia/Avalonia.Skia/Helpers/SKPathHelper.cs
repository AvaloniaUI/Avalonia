using System;
using Avalonia.Media;
using Avalonia.Utilities;
using Avalonia.NSkia;

namespace Avalonia.Skia.Helpers;

internal static class SKPathHelper
{
    /// <summary>
    /// Gets the tight bounds of a path with the path ops algorithm, which includes the points of move verbs.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The tight bounds, or an empty rectangle if they cannot be computed.</returns>
    public static SkRect GetTightBounds(SkPath path)
    {
        var bounds = default(SkRect);
        return SkPathOps.TightBounds(path, ref bounds) ? bounds : default;
    }

    /// <summary>
    /// Creates a new path that is a closed version of the source path.
    /// </summary>
    /// <param name="path">The source path.</param>
    /// <returns>A closed path.</returns>
    public static SkPath CreateClosedPath(SkPath path)
    {
        using var iter = new SkPath.Iter(path, true);
        SkPath.Verb verb;
        Span<SkPoint> points = stackalloc SkPoint[4];
        using var builder = new SkPathBuilder();
        while ((verb = iter.Next(points)) != SkPath.Verb.Done)
        {
            if (verb == SkPath.Verb.Move)
                builder.MoveTo(points[0]);
            else if (verb == SkPath.Verb.Line)
                builder.LineTo(points[1]);
            else if (verb == SkPath.Verb.Close)
                builder.Close();
            else if (verb == SkPath.Verb.Quad)
                builder.QuadTo(points[1], points[2]);
            else if (verb == SkPath.Verb.Cubic)
                builder.CubicTo(points[1], points[2], points[3]);
            else if (verb == SkPath.Verb.Conic)
                builder.ConicTo(points[1], points[2], iter.ConicWeight);

        }

        return builder.Detach();
    }

    /// <summary>
    /// Creates a path that is the result of a pen being applied to the stroke of the given path.
    /// </summary>
    /// <param name="path">The path to stroke.</param>
    /// <param name="pen">The pen to use to stroke the path.</param>
    /// <returns>The resulting path, or null if the pen has 0 thickness.</returns>
    public static SkPath? CreateStrokedPath(SkPath path, IPen pen)
    {
        if (MathUtilities.IsZero(pen.Thickness))
            return null;

        var paint = SKPaintCache.Shared.Get();
        paint.SetStroke(true);
        paint.StrokeWidth = (float)pen.Thickness;
        paint.StrokeCap = pen.LineCap.ToSkStrokeCap();
        paint.StrokeJoin = pen.LineJoin.ToSkStrokeJoin();
        paint.StrokeMiter = (float)pen.MiterLimit;

        if (DrawingContextHelper.TryCreateSkDashEffect(pen, out var dashEffect))
            paint.PathEffect = dashEffect;

        using var resultBuilder = new SkPathBuilder();
        SkPathUtils.FillPathWithPaint(path, paint, resultBuilder);
        // The paint holds its own reference to the effect until it is reset.
        dashEffect?.Dispose();
        SKPaintCache.Shared.ReturnReset(paint);
        return resultBuilder.Detach();
    }
}
