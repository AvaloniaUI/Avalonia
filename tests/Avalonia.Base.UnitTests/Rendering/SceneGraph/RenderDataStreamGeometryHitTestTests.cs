using System;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.Rendering.SceneGraph;
using Avalonia.UnitTests;
using Avalonia.Utilities;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Rendering.SceneGraph;

public class RenderDataStreamGeometryHitTestTests : ScopedTestBase
{
    private static readonly Rect s_first = new(0, 0, 10, 10);
    private static readonly Rect s_second = new(100, 100, 10, 10);

    // Started in the constructor body, because the base constructor replaces the locator.
    private readonly IDisposable _app;

    public RenderDataStreamGeometryHitTestTests()
    {
        _app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
    }

    public override void Dispose()
    {
        _app.Dispose();
        base.Dispose();
    }

    private static RectangleGeometry Rectangle(double x, double y, double width, double height) =>
        new(new Rect(x, y, width, height));

    public enum Shape
    {
        Line,
        LineWithoutPen,
        Rectangle,
        Ellipse,
        GlyphRun,
        Bitmap,
        Custom
    }

    private static void Draw(RenderDataStream stream, Shape shape, Rect rect)
    {
        var pen = new ImmutablePen(Brushes.Black, 2);
        switch (shape)
        {
            case Shape.Line:
                stream.DrawLine(pen, pen, rect.TopLeft, rect.BottomRight);
                break;
            case Shape.LineWithoutPen:
                stream.DrawLine(null, null, rect.TopLeft, rect.BottomRight);
                break;
            case Shape.Rectangle:
                stream.DrawRectangle(Brushes.Black, null, null, new RoundedRect(rect), default);
                break;
            case Shape.Ellipse:
                stream.DrawEllipse(Brushes.Black, null, null, rect);
                break;
            case Shape.GlyphRun:
                stream.DrawGlyphRun(Brushes.Black,
                    RefCountable.Create(Mock.Of<IGlyphRunImpl>(x => x.Bounds == rect)));
                break;
            case Shape.Bitmap:
                stream.DrawBitmap(RefCountable.Create(Mock.Of<IBitmapImpl>()), 1, rect, rect);
                break;
            case Shape.Custom:
                var operation = new Mock<ICustomDrawOperation>();
                operation.Setup(x => x.HitTest(It.IsAny<Geometry>())).Returns(IntersectionResult.Empty);
                stream.DrawCustom(operation.Object);
                break;
        }
    }

    [Theory]
    [InlineData(Shape.Line)]
    [InlineData(Shape.LineWithoutPen)]
    [InlineData(Shape.Rectangle)]
    [InlineData(Shape.Ellipse)]
    [InlineData(Shape.GlyphRun)]
    [InlineData(Shape.Bitmap)]
    [InlineData(Shape.Custom)]
    public void Missing_A_Shape_Continues_With_The_Next_One(Shape shape)
    {
        using var stream = new RenderDataStream();
        Draw(stream, shape, s_first);
        Draw(stream, Shape.Rectangle, s_second);

        Assert.True(stream.HitTest(Rectangle(102, 102, 2, 2)) > IntersectionResult.Empty);
        stream.DisposeResources();
    }

    [Theory]
    [InlineData(Shape.GlyphRun)]
    [InlineData(Shape.Bitmap)]
    public void Bounds_Based_Content_Reports_How_It_Intersects(Shape shape)
    {
        using var stream = new RenderDataStream();
        Draw(stream, shape, s_first);

        Assert.Equal(IntersectionResult.Empty, stream.HitTest(Rectangle(500, 500, 5, 5)));
        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(5, 5, 20, 20)));
        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(Rectangle(2, 2, 2, 2)));
        Assert.Equal(IntersectionResult.FullyInside, stream.HitTest(Rectangle(-5, -5, 30, 30)));
        stream.DisposeResources();
    }

    [Fact]
    public void Geometry_Crossing_A_Clip_Edge_Hits_The_Clipped_Content()
    {
        using var stream = new RenderDataStream();
        stream.PushClip(new RoundedRect(new Rect(0, 0, 100, 100)));
        Draw(stream, Shape.Rectangle, new Rect(0, 0, 100, 100));
        stream.Pop();

        Assert.True(stream.HitTest(Rectangle(90, 90, 20, 20)) > IntersectionResult.Empty);
        Assert.True(stream.HitTest(Rectangle(-10, -10, 200, 200)) > IntersectionResult.Empty);
    }

    [Fact]
    public void Geometry_Outside_A_Clip_Misses_The_Clipped_Content()
    {
        using var stream = new RenderDataStream();
        stream.PushClip(new RoundedRect(new Rect(0, 0, 10, 10)));
        Draw(stream, Shape.Rectangle, new Rect(0, 0, 100, 100));
        stream.Pop();

        Assert.Equal(IntersectionResult.Empty, stream.HitTest(Rectangle(50, 50, 10, 10)));
    }

    [Fact]
    public void Flat_Geometry_On_A_Clip_Edge_Is_Inside_The_Clip()
    {
        using var stream = new RenderDataStream();
        stream.PushClip(new RoundedRect(new Rect(0, 0, 100, 100)));
        stream.DrawBitmap(RefCountable.Create(Mock.Of<IBitmapImpl>()), 1, s_first, new Rect(0, 0, 100, 100));
        stream.Pop();

        Assert.True(stream.HitTest(Rectangle(10, 0, 20, 0)) > IntersectionResult.Empty);
        stream.DisposeResources();
    }

    [Fact]
    public void Empty_Stream_Reports_Empty()
    {
        using var stream = new RenderDataStream();

        Assert.Equal(IntersectionResult.Empty, stream.HitTest(Rectangle(0, 0, 10, 10)));
    }

    [Fact]
    public void Missed_Geometry_Reports_Empty()
    {
        using var stream = new RenderDataStream();
        stream.DrawGeometry(Brushes.Black, null, null, new RectangleGeometry(s_first).PlatformImpl);

        Assert.Equal(IntersectionResult.Empty, stream.HitTest(Rectangle(500, 500, 5, 5)));
    }

    [Fact]
    public void Nested_Transforms_Are_All_Applied()
    {
        using var stream = new RenderDataStream();
        stream.PushTransform(Matrix.CreateTranslation(100, 0));
        stream.PushTransform(Matrix.CreateTranslation(50, 0));
        Draw(stream, Shape.Rectangle, s_first);
        stream.Pop();
        stream.Pop();

        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(Rectangle(152, 2, 2, 2)));
        Assert.Equal(IntersectionResult.Empty, stream.HitTest(Rectangle(52, 2, 2, 2)));
    }

    [Fact]
    public void Transform_Of_The_Tested_Geometry_Is_Kept()
    {
        using var stream = new RenderDataStream();
        stream.PushTransform(Matrix.CreateTranslation(50, 0));
        Draw(stream, Shape.Rectangle, s_first);
        stream.Pop();

        var geometry = Rectangle(2, 2, 2, 2);
        geometry.Transform = new TranslateTransform(50, 0);

        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(geometry));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Content_Hidden_By_A_Clip_Is_Missed(bool geometryClip)
    {
        using var stream = new RenderDataStream();
        PushClip(stream, new Rect(0, 0, 100, 100), geometryClip);
        stream.PushTransform(Matrix.CreateTranslation(20, 0));
        Draw(stream, Shape.Rectangle, new Rect(100, 0, 50, 50));
        stream.Pop();
        stream.Pop();
        Draw(stream, Shape.Rectangle, new Rect(300, 0, 10, 10));

        Assert.Equal(IntersectionResult.Empty, stream.HitTest(Rectangle(90, 0, 60, 10)));
        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(Rectangle(302, 2, 2, 2)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Geometry_Covering_A_Clip_Contains_The_Clipped_Content(bool geometryClip)
    {
        using var stream = new RenderDataStream();
        PushClip(stream, new Rect(0, 0, 100, 100), geometryClip);
        Draw(stream, Shape.Rectangle, new Rect(0, 0, 500, 500));
        stream.Pop();

        Assert.Equal(IntersectionResult.FullyInside, stream.HitTest(Rectangle(-10, -10, 200, 200)));
        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(50, 50, 100, 100)));
        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(Rectangle(50, 50, 10, 10)));
    }

    private static void PushClip(RenderDataStream stream, Rect rect, bool geometryClip)
    {
        if (geometryClip)
            stream.PushGeometryClip(new RectangleGeometry(rect).PlatformImpl);
        else
            stream.PushClip(new RoundedRect(rect));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Result_Describes_All_Shapes(bool reversed)
    {
        using var stream = new RenderDataStream();
        Draw(stream, Shape.Rectangle, reversed ? s_second : s_first);
        Draw(stream, Shape.Rectangle, reversed ? s_first : s_second);

        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(-5, -5, 30, 30)));
        Assert.Equal(IntersectionResult.FullyInside, stream.HitTest(Rectangle(-5, -5, 200, 200)));
        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(Rectangle(2, 2, 2, 2)));
        Assert.Equal(IntersectionResult.Empty, stream.HitTest(Rectangle(50, 50, 5, 5)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shape_Containing_The_Geometry_Decides_The_Result(bool reversed)
    {
        var small = new Rect(0, 0, 10, 10);
        var large = new Rect(0, 0, 100, 100);
        using var stream = new RenderDataStream();
        Draw(stream, Shape.Rectangle, reversed ? large : small);
        Draw(stream, Shape.Rectangle, reversed ? small : large);

        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(Rectangle(5, 5, 20, 20)));
    }

    [Fact]
    public void Shape_In_A_Missed_Clip_Lies_Outside_The_Geometry()
    {
        using var stream = new RenderDataStream();
        Draw(stream, Shape.Rectangle, s_first);
        stream.PushClip(new RoundedRect(s_second));
        Draw(stream, Shape.Rectangle, s_second);
        stream.Pop();

        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(-5, -5, 30, 30)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Content_Hidden_By_A_Clip_Does_Not_Extend_The_Visible_Content(bool geometryClip)
    {
        using var stream = new RenderDataStream();
        PushClip(stream, new Rect(0, 0, 100, 100), geometryClip);
        Draw(stream, Shape.Rectangle, new Rect(20, 20, 10, 10));
        Draw(stream, Shape.Rectangle, new Rect(200, 200, 10, 10));
        Draw(stream, Shape.Bitmap, new Rect(200, 20, 10, 10));
        stream.Pop();

        Assert.Equal(IntersectionResult.FullyInside, stream.HitTest(Rectangle(10, 10, 50, 50)));
        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(25, 25, 50, 50)));
        stream.DisposeResources();
    }

    [Theory]
    [InlineData(Shape.Rectangle)]
    [InlineData(Shape.Bitmap)]
    public void Geometry_Covering_The_Visible_Part_Of_A_Shape_Contains_It(Shape shape)
    {
        using var stream = new RenderDataStream();
        stream.PushClip(new RoundedRect(new Rect(0, 0, 100, 100)));
        stream.PushTransform(Matrix.CreateTranslation(80, 10));
        Draw(stream, shape, new Rect(0, 0, 50, 50));
        stream.Pop();
        stream.Pop();

        Assert.Equal(IntersectionResult.FullyInside, stream.HitTest(Rectangle(70, 5, 200, 80)));
        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(90, 5, 200, 80)));
        stream.DisposeResources();
    }

    [Fact]
    public void Flat_Geometry_Misses_Content_Hidden_By_A_Clip()
    {
        using var stream = new RenderDataStream();
        stream.PushClip(new RoundedRect(new Rect(0, 0, 100, 100)));
        Draw(stream, Shape.Bitmap, new Rect(150, 20, 50, 50));
        stream.Pop();

        Assert.Equal(IntersectionResult.Empty, stream.HitTest(new LineGeometry(new Point(50, 40), new Point(300, 40))));
        stream.DisposeResources();
    }

    [Fact]
    public void Enclosed_Custom_Operation_Without_A_Geometry_Hit_Test_Is_Not_Outside()
    {
        var operation = new Mock<ICustomDrawOperation>();
        operation.Setup(x => x.Bounds).Returns(new Rect(20, 20, 20, 20));
        operation.Setup(x => x.HitTest(It.IsAny<Geometry>())).Returns(IntersectionResult.Empty);
        using var stream = new RenderDataStream();
        Draw(stream, Shape.Rectangle, new Rect(20, 20, 50, 50));
        stream.DrawCustom(operation.Object);

        Assert.Equal(IntersectionResult.FullyInside, stream.HitTest(Rectangle(0, 0, 100, 100)));

        operation.Setup(x => x.Bounds).Returns(new Rect(20, 20, 200, 20));
        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(0, 0, 100, 100)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Custom_Operation_Is_Tested_With_The_Visible_Part_Of_The_Geometry(bool hidden)
    {
        var operation = new Mock<ICustomDrawOperation>();
        operation.Setup(x => x.Bounds).Returns(new Rect(hidden ? 200 : 0, 0, 500, 500));
        operation.Setup(x => x.HitTest(It.IsAny<Geometry>())).Returns(IntersectionResult.FullyContains);
        using var stream = new RenderDataStream();
        stream.PushClip(new RoundedRect(new Rect(0, 0, 100, 100)));
        stream.DrawCustom(operation.Object);
        stream.Pop();

        Assert.Equal(hidden ? IntersectionResult.Empty : IntersectionResult.Intersects,
            stream.HitTest(Rectangle(50, 50, 200, 10)));
    }

    [Fact]
    public void Shapes_That_Cannot_Change_The_Result_Are_Not_Compared()
    {
        var pen = new ImmutablePen(Brushes.Black, 2);
        var skipped = new Mock<IGeometryImpl>();
        skipped.Setup(x => x.Bounds).Returns(new Rect(0, 0, 50, 50));
        skipped.As<IRenderDataGeometry>().Setup(x => x.GeometryImpl).Returns(skipped.Object);
        using var stream = new RenderDataStream();
        stream.DrawRectangle(Brushes.Black, null, null, new RoundedRect(new Rect(0, 0, 50, 50)), default);
        stream.DrawGeometry(null, pen, pen, skipped.Object);

        Assert.Equal(IntersectionResult.Intersects, stream.HitTest(Rectangle(20, 20, 100, 100)));
        skipped.Verify(x => x.GetWidenedGeometry(It.IsAny<IPen>()), Times.Never);

        Draw(stream, Shape.Rectangle, new Rect(0, 0, 200, 200));
        Assert.Equal(IntersectionResult.FullyContains, stream.HitTest(Rectangle(20, 20, 100, 100)));
    }
}
