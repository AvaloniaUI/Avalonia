using Avalonia.NSkia;
using Xunit;

namespace Avalonia.Skia.UnitTests;

public class CombinedGeometryImplTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Combining_Fill_With_Empty_Stroke_Returns_Fill_Bounds(bool curved, bool nullStroke)
    {
        using var builder = new SkPathBuilder();
        builder.MoveTo(0, 0);
        if (curved)
            builder.QuadTo(200, 0, 0, 100);
        else
        {
            builder.LineTo(100, 0);
            builder.LineTo(100, 100);
            builder.LineTo(0, 100);
        }
        builder.Close();
        using var fill = builder.Detach();

        using var stroke = nullStroke ? null : new SkPath();

        var result = new CombinedGeometryImpl(stroke, fill);

        HitTesting.AssertGeometryCanBeShared(result, new Point(50, 50));
        Assert.Equal(new Rect(0, 0, 100, 100), result.Bounds);
    }
}
