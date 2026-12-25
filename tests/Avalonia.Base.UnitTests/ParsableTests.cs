using System;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.UnitTests;

namespace Avalonia.Base.UnitTests;

public class FontFamilyParsingTests() : ParsableTestsBase<FontFamily>(
    "Courier New", x => x.Name == "Courier New", "");

public class TextTrimmingParsingTests() : ParsableTestsBase<TextTrimming>(
    "wordEllipsis", x => x == TextTrimming.WordEllipsis, "", "unknown");

public class TextDecorationCollectionParsingTests() : ParsableTestsBase<TextDecorationCollection>(
    "Underline, Strikethrough",
    x => x.Select(d => d.Location).SequenceEqual([TextDecorationLocation.Underline, TextDecorationLocation.Strikethrough]),
    "unknown", "Underline,", "Underline,Underline");

public class FontFeatureCollectionParsingTests() : ParsableTestsBase<FontFeatureCollection>(
    "aalt=2, -kern", x => x.SequenceEqual([FontFeature.Parse("aalt=2"), FontFeature.Parse("-kern")]));

public class TransformOperationsParsingTests() : ParsableTestsBase<TransformOperations>(
    "translate(1px, 2px)", x => x.Value == Matrix.CreateTranslation(1, 2),
    "", "abc", ")(", "scale(1px)", "scale(abc)", "unknown(1)");

public abstract class PlatformParsingTestsBase<T> : ParsableTestsBase<T>
    where T : IParsable<T>
{
    private readonly IDisposable _app;

    protected PlatformParsingTestsBase(string text, Func<T, bool> isExpected, params string[] invalid)
        : base(text, isExpected, invalid)
    {
        _app = UnitTestApplication.Start(TestServices.StyledWindow);
    }

    public override void Dispose()
    {
        _app.Dispose();
        base.Dispose();
    }
}

public abstract class GeometryParsingTestsBase<T>(Func<T, bool> isExpected)
    : PlatformParsingTestsBase<T>("M 1,2 L 3,4", isExpected, "abc", "M 1", "M 1,2 L x", "F 5")
    where T : IParsable<T>;

public class GeometryParsingTests() : GeometryParsingTestsBase<Geometry>(x => x.Bounds.TopLeft == new Point(1, 2));

public class StreamGeometryParsingTests() : GeometryParsingTestsBase<StreamGeometry>(x => x.Bounds.TopLeft == new Point(1, 2));

public class PathGeometryParsingTests() : GeometryParsingTestsBase<PathGeometry>(x => x.Figures![0].StartPoint == new Point(1, 2));

public class PathFiguresParsingTests() : GeometryParsingTestsBase<PathFigures>(x => x[0].StartPoint == new Point(1, 2));
