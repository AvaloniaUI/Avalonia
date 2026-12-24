using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.UnitTests;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.UnitTests;

public class ImmutableGeometryTests
{
    [Fact]
    public void ImmutableGeometry_Query_Methods_Match_And_Survive_Source_Mutation()
    {
        using var app = UnitTestApplication.Start(
            TestServices.MockPlatformRenderInterface.With(renderInterface: new PlatformRenderInterface()));

        var rect = new RectangleGeometry(new Rect(10, 20, 40, 60));
        var immutable = rect.ToImmutable();
        var pen = new ImmutablePen(Brushes.Black, 4);

        // Mutate original geometry after snapshotting.
        rect.Rect = new Rect(0, 0, 5, 5);

        Assert.Equal(new Rect(10, 20, 40, 60), immutable.Bounds);
        Assert.Equal(200, immutable.ContourLength, 2);
        Assert.Equal(new Rect(8, 18, 44, 64), immutable.GetRenderBounds(pen));
        Assert.True(immutable.FillContains(new Point(30, 50)));
        Assert.False(immutable.FillContains(new Point(2, 2)));
        Assert.True(immutable.StrokeContains(pen, new Point(10, 20)));
        Assert.False(immutable.StrokeContains(pen, new Point(30, 50)));
        Assert.True(immutable.TryGetPointAtDistance(20, out var point));
        Assert.Equal(new Point(30, 20), point);
        Assert.True(immutable.TryGetPointAndTangentAtDistance(20, out var p2, out var tangent));
        Assert.Equal(new Point(30, 20), p2);
        Assert.Equal(new Point(1, 0), tangent);
    }

    [Fact]
    public async Task ImmutableGeometry_Is_Thread_Safe_For_Concurrent_Queries()
    {
        using var app = UnitTestApplication.Start(
            TestServices.MockPlatformRenderInterface.With(renderInterface: new PlatformRenderInterface()));

        var stream = new StreamGeometry();
        using (var ctx = stream.Open())
        {
            ctx.BeginFigure(new Point(0, 0), true);
            ctx.LineTo(new Point(100, 0));
            ctx.LineTo(new Point(100, 100));
            ctx.LineTo(new Point(0, 100));
            ctx.EndFigure(true);
        }

        var immutable = stream.ToImmutable();
        var pen = new ImmutablePen(Brushes.Black, 2);

        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                Assert.Equal(new Rect(0, 0, 100, 100), immutable.Bounds);
                Assert.Equal(400, immutable.ContourLength, 2);
                Assert.True(immutable.FillContains(new Point(50, 50)));
                Assert.True(immutable.StrokeContains(pen, new Point(0, 50)));
                Assert.Equal(new Rect(-1, -1, 102, 102), immutable.GetRenderBounds(pen));
                Assert.True(immutable.TryGetPointAtDistance(50, out var pt));
                Assert.Equal(new Point(50, 0), pt);
                Assert.True(immutable.TryGetPointAndTangentAtDistance(50, out var pt2, out var tan));
                Assert.Equal(new Point(50, 0), pt2);
                Assert.Equal(new Point(1, 0), tan);
            }
        }));

        await Task.WhenAll(tasks);
    }

    [Fact]
    public void ImmediateDrawingContext_Renders_And_Clips_IImmutableGeometry()
    {
        using var app = UnitTestApplication.Start(
            TestServices.MockPlatformRenderInterface.With(renderInterface: new PlatformRenderInterface()));

        var fillGeometry = new RectangleGeometry(new Rect(0, 0, 20, 20)).ToImmutable();
        var clipGeometry = new RectangleGeometry(new Rect(5, 5, 10, 10)).ToImmutable();

        var info = new SKImageInfo(20, 20, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var createInfo = new DrawingContextImpl.CreateInfo
        {
            Canvas = canvas,
            Dpi = new Vector(96, 96)
        };

        using (var impl = new DrawingContextImpl(createInfo))
        using (var context = new ImmediateDrawingContext(impl, ownsImpl: false))
        {
            using (context.PushGeometryClip(clipGeometry))
            {
                context.DrawGeometry(Brushes.Red, null, fillGeometry);
            }
        }

        // Inside clip (5..15, 5..15): red
        Assert.Equal(SKColors.Red, bitmap.GetPixel(10, 10));
        // Outside clip: transparent
        Assert.Equal(0, bitmap.GetPixel(2, 2).Alpha);
        Assert.Equal(0, bitmap.GetPixel(18, 18).Alpha);
    }
}
