using System;
using System.Globalization;
using Avalonia.Animation;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests;

public class PointParsingTests() : ParsableFormattableTestsBase<Point>(
    new(1.5, -2), "1.5, -2", "1,5; -2", "", "1", "1,", "1,,2", "1,2,3", "1,2,", "1,abc");

public class SizeParsingTests() : ParsableFormattableTestsBase<Size>(
    new(1.5, 2), "1.5, 2", "1,5; 2", "", "1", "1,2,3");

public class VectorParsingTests() : ParsableFormattableTestsBase<Vector>(
    new(1.5, -2), "1.5, -2", "1,5; -2", "", "1", "1,2,3");

public class Vector3DParsingTests() : ParsableFormattableTestsBase<Vector3D>(
    new(1.5, -2, 3), "1.5, -2, 3", "1,5; -2; 3", "", "1,2", "1,2,3,4");

public class RectParsingTests() : ParsableFormattableTestsBase<Rect>(
    new(1.5, -2, 3, 4), "1.5, -2, 3, 4", "1,5; -2; 3; 4", "", "1,2,3", "1,2,3,4,5");

public class RoundedRectParsingTests() : ParsableFormattableTestsBase<RoundedRect>(
    new(new Rect(1.5, 2, 3, 4), 5, 6, 7, 8), "1.5, 2, 3, 4, 5, 6, 7, 8", "1,5; 2; 3; 4; 5; 6; 7; 8",
    "", "1,2,3", "1,2,3,4,5,6,7", "1,2,3,4,abc", "1,2,3,4,5,6,7,8,9,10,11,12,13")
{
    [Theory]
    [InlineData("1, 2, 3, 4")]
    [InlineData("1, 2, 3, 4, 5")]
    [InlineData("1, 2, 3, 4, 5, 6")]
    [InlineData("1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12")]
    public void Round_Trips_Each_Radii_Form(string s) => Assert.Equal(s, RoundedRect.Parse(s).ToString());
}

public class PixelPointParsingTests() : ParsableFormattableTestsBase<PixelPoint>(
    new(1, -2), "1, -2", "1; -2", "", "1", "1.5,2", "1,2,3");

public class PixelVectorParsingTests() : ParsableFormattableTestsBase<PixelVector>(
    new(1, -2), "1, -2", "1; -2", "", "1", "1.5,2", "1,2,3");

public class PixelSizeParsingTests() : ParsableFormattableTestsBase<PixelSize>(
    new(1, 2), "1, 2", "1; 2", "", "1", "1.5,2", "1,2,3");

public class PixelRectParsingTests() : ParsableFormattableTestsBase<PixelRect>(
    new(1, -2, 3, 4), "1, -2, 3, 4", "1; -2; 3; 4", "", "1,2,3", "1,2,3,4,5");

public class ThicknessParsingTests() : ParsableFormattableTestsBase<Thickness>(
    new(1.5, 2, 3, 4), "1.5,2,3,4", "1,5;2;3;4", "", "1,", "1,abc", "1,2,3", "1,2,3,4,5");

public class CornerRadiusParsingTests() : ParsableFormattableTestsBase<CornerRadius>(
    new(1.5, 2, 3, 4), "1.5,2,3,4", "1,5;2;3;4", "", "1,", "1,abc", "1,2,3", "1,2,3,4,5");

public class RelativePointParsingTests() : ParsableFormattableTestsBase<RelativePoint>(
    new(0.125, 0.5, RelativeUnit.Relative), "12.5%, 50%", "12,5%; 50%", "", "%,%", "10%,20", "10,20%");

public class RelativeRectParsingTests() : ParsableFormattableTestsBase<RelativeRect>(
    new(0.125, 0.5, 0.25, 1, RelativeUnit.Relative), "12.5%, 50%, 25%, 100%", "12,5%; 50%; 25%; 100%",
    "", "1,2,3", "10%,20%,30%,40");

public class RelativeScalarParsingTests() : ParsableFormattableTestsBase<RelativeScalar>(
    new(0.125, RelativeUnit.Relative), "12.5%", "12,5%", "", "%", "abc");

public class CueParsingTests() : ParsableFormattableTestsBase<Cue>(
    new(0.125), "12.5%", "12,5%", "", "%", "abc", "101%", "-1%", "NaN");

public class IterationCountParsingTests() : ParsableFormattableTestsBase<IterationCount>(
    new(3), "3", null, "", "-1", "1.5", "abc");

public class InfiniteIterationCountParsingTests() : ParsableFormattableTestsBase<IterationCount>(
    IterationCount.Infinite, "Infinite");

public class KeySplineParsingTests() : ParsableFormattableTestsBase<KeySpline>(
    new(0.25, 0.5, 0.75, 1), "0.25, 0.5, 0.75, 1", "0,25; 0,5; 0,75; 1", "", "1,2,3", "1,2,3,4,5");

public class KeyGestureParsingTests() : ParsableFormattableTestsBase<KeyGesture>(
    new(Key.A, KeyModifiers.Control | KeyModifiers.Shift), "Ctrl+Shift+A", null, "", "Ctrl+Unknown");

public class ColorParsingTests() : ParsableFormattableTestsBase<Color>(
    Color.FromArgb(0x80, 1, 2, 3), "#80010203", null, "", "#12", "unknown");

public class HslColorParsingTests() : ParsableFormattableTestsBase<HslColor>(
    new(0.5, 120, 0.25, 0.75), "hsla(120, 0.25, 0.75, 0.5)", null, "", "hsl(1,2)", "Red");

public class HsvColorParsingTests() : ParsableFormattableTestsBase<HsvColor>(
    new(0.5, 120, 0.25, 0.75), "hsva(120, 0.25, 0.75, 0.5)", null, "", "hsv(1,2)", "Red");

public class BoxShadowParsingTests() : ParsableFormattableTestsBase<BoxShadow>(
    new() { IsInset = true, OffsetX = 1.5, OffsetY = 2, Blur = 3, Spread = 4, Color = Colors.Red },
    "inset 1.5 2 3 4 Red", null, "", "1 2", "1 2 3", "inset 1 2", "1 2 3 4 5 Red", "1 2 rgb(1,2,3");

public class BoxShadowsParsingTests() : ParsableFormattableTestsBase<BoxShadows>(
    new(new() { OffsetX = 1.5, Color = Colors.Red }, [new() { OffsetY = 2, Color = Colors.Blue }]),
    "1.5 0 Red, 0 2 Blue", null, "1 2", "1 2 Red, abc", "1 2 rgb(1,2,3");

public class OpenTypeTagParsingTests() : ParsableFormattableTestsBase<OpenTypeTag>(
    new('w', 'g', 'h', 't'), "wght");

public class FontVariationParsingTests() : ParsableFormattableTestsBase<FontVariation>(
    new(OpenTypeTag.Parse("wght"), 700.5), "wght=700.5", null, "", "wght", "wght=", "wght=abc", "toolong=1", "wght=1,wdth=2");

public class FontVariationSettingsParsingTests() : ParsableFormattableTestsBase<FontVariationSettings>(
    new([new(OpenTypeTag.Parse("wght"), 700.5), new(OpenTypeTag.Parse("wdth"), 85)]),
    "wdth=85,wght=700.5", null, "wght", "wght=abc", "toolong=1");

public class UnicodeRangeParsingTests() : ParsableFormattableTestsBase<UnicodeRange>(
    new(0x20, 0x10FFFD), "U+20-10FFFD", null, "", "xyz", "20,xyz");

public class UnicodeRangeSegmentParsingTests() : ParsableFormattableTestsBase<UnicodeRangeSegment>(
    new(0x20AC, 0x20AC), "U+20AC", null, "", "xyz", "1-2-3", "2?-30");

public class FontFeatureParsingTests() : ParsableFormattableTestsBase<FontFeature>(
    new() { Tag = "aalt", Value = 2, Start = 3, End = 5 }, "aalt[3:5]=2")
{
    [Fact]
    public void Invalid_String_Fails_TryParse_But_Parses_To_Default()
    {
        Assert.False(FontFeature.TryParse("toolong", null, out _));
        Assert.Equal(new FontFeature(), FontFeature.Parse("toolong", null));
    }
}

/// <summary>
/// <see cref="Matrix"/> does not use the shared tests because its string form cannot be parsed back.
/// </summary>
public class MatrixParsingTests
{
    private static readonly CultureInfo s_german = CultureInfo.GetCultureInfo("de-DE");

    [Fact]
    public void Parses_Using_Provider()
    {
        Assert.Equal(new Matrix(1.5, 2, 3, 4, 5, 6), Matrix.Parse("1,5; 2; 3; 4; 5; 6", s_german));
        Assert.Equal(new Matrix(1, 2, 7, 3, 4, 8, 5, 6, 9), Matrix.Parse("1,2,3,4,5,6,7,8,9", null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1,2,3,4,5")]
    [InlineData("1,2,3,4,5,6,7")]
    [InlineData("1,2,3,4,5,6,7,8,9,10")]
    public void TryParse_Rejects_Invalid_Strings(string? s) => Assert.False(Matrix.TryParse(s, null, out _));

    [Fact]
    public void Formats_Using_Provider()
    {
        var matrix = new Matrix(1.5, 2, 3, 4, 5, 6);
        var oldCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = s_german;

        try
        {
            Assert.Contains("M11:1,5 ", matrix.ToString(null, s_german));
            Assert.Contains("M11:1.5 ", matrix.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = oldCulture;
        }
    }
}

public class FormatStringParsingTests
{
    public static TheoryData<IFormattable, string> Values => new()
    {
        { new Point(1.234, 2), "1.2, 2.0" },
        { new PixelPoint(1, 2), "1.0, 2.0" },
        { new Rect(1.234, 2, 3, 4), "1.2, 2.0, 3.0, 4.0" },
        { new Thickness(1.234), "1.2,1.2,1.2,1.2" },
        { new RelativePoint(0.12345, 0.5, RelativeUnit.Relative), "12.3%, 50.0%" },
        { new RelativeRect(0.12345, 0.5, 1, 1, RelativeUnit.Relative), "12.3%, 50.0%, 100.0%, 100.0%" },
        { new Cue(0.12345), "12.3%" },
        { IterationCount.Infinite, "Infinite" },
        { new FontVariation(OpenTypeTag.Parse("wght"), 1.234), "wght=1.2" },
        { new Matrix(1.234, 0, 0, 1, 0, 0), "{ {M11:1.2 M12:0.0} {M21:0.0 M22:1.0} {M31:0.0 M32:0.0} }" },
    };

    [Theory]
    [MemberData(nameof(Values), DisableDiscoveryEnumeration = true)]
    public void Format_Applies_To_Each_Number(IFormattable value, string expected) =>
        Assert.Equal(expected, value.ToString("F1", null));

    public static TheoryData<IFormattable> FormattableValues => new()
    {
        new Point(1, 2),
        Colors.Red,
        new KeyGesture(Key.A),
        new FontFeature { Tag = "aalt" },
    };

    [Theory]
    [MemberData(nameof(FormattableValues), DisableDiscoveryEnumeration = true)]
    public void Rejects_Invalid_Format(IFormattable value) =>
        Assert.Throws<FormatException>(() => value.ToString("Q", null));
}
