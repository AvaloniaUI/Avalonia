using System;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Media;

public class ImmutableGeometryTests
{
    [Fact]
    public void Geometry_Implements_IGeometry_And_Not_IImmutableGeometry()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        Geometry geometry = new RectangleGeometry(new Rect(0, 0, 10, 20));

        Assert.IsAssignableFrom<IGeometry>(geometry);
        Assert.False(geometry is IImmutableGeometry);
    }

    [Fact]
    public void ToImmutable_Returns_Immutable_Snapshot_With_Matching_Bounds()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var rect = new RectangleGeometry(new Rect(5, 10, 20, 30));
        var immutable = rect.ToImmutable();

        Assert.NotNull(immutable);
        Assert.IsAssignableFrom<IImmutableGeometry>(immutable);
        Assert.IsAssignableFrom<IGeometry>(immutable);
        Assert.Equal(new Rect(5, 10, 20, 30), immutable.Bounds);
    }

    [Fact]
    public void GeometryExtensions_ToImmutable_Converts_Mutable_And_Returns_Same_For_Immutable()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        IGeometry mutable = new EllipseGeometry(new Rect(1, 2, 30, 40));
        var immutable = mutable.ToImmutable();

        Assert.NotNull(immutable);
        Assert.Equal(new Rect(1, 2, 30, 40), immutable.Bounds);
        Assert.Same(immutable, immutable.ToImmutable());
    }

    [Fact]
    public void GeometryExtensions_ToImmutable_Throws_On_Null()
    {
        Assert.Throws<ArgumentNullException>(() => GeometryExtensions.ToImmutable(null!));
    }

    [Fact]
    public void Mutating_Geometry_Does_Not_Affect_Immutable_Snapshot()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var rect = new RectangleGeometry(new Rect(0, 0, 10, 10));
        var snapshot = rect.ToImmutable();

        rect.Rect = new Rect(0, 0, 50, 50);

        Assert.Equal(new Rect(0, 0, 10, 10), snapshot.Bounds);
        Assert.Equal(new Rect(0, 0, 50, 50), rect.Bounds);
    }

    [Fact]
    public void Mutating_Geometry_Transform_Does_Not_Affect_Immutable_Snapshot()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var transform = new TranslateTransform(5, 10);
        var rect = new RectangleGeometry(new Rect(0, 0, 10, 10)) { Transform = transform };
        var snapshot = rect.ToImmutable();

        transform.X = 100;

        Assert.Equal(new Rect(5, 10, 10, 10), snapshot.Bounds);
        Assert.Equal(new Rect(100, 10, 10, 10), rect.Bounds);
    }

    [Fact]
    public void Mutating_StreamGeometry_Does_Not_Affect_Immutable_Snapshot()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var stream = new StreamGeometry();
        using (var ctx = stream.Open())
        {
            ctx.BeginFigure(new Point(0, 0), true);
            ctx.LineTo(new Point(10, 0));
            ctx.LineTo(new Point(10, 10));
            ctx.EndFigure(true);
        }

        var snapshot = stream.ToImmutable();

        using (var ctx = stream.Open())
        {
            ctx.BeginFigure(new Point(0, 0), true);
            ctx.LineTo(new Point(100, 100));
            ctx.EndFigure(true);
        }

        Assert.Equal(new Rect(0, 0, 10, 10), snapshot.Bounds);
        Assert.Equal(new Rect(0, 0, 100, 100), stream.Bounds);
    }

    [Fact]
    public void Empty_Geometry_ToImmutable_Returns_Empty_Immutable_Geometry()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var emptyGroup = new GeometryGroup();
        var immutable = emptyGroup.ToImmutable();

        Assert.NotNull(immutable);
        Assert.Same(immutable, immutable.ToImmutable());
        Assert.Equal(default, immutable.Bounds);
        Assert.Equal(0, immutable.ContourLength);
        Assert.Equal(default, immutable.GetRenderBounds(null));
        Assert.False(immutable.FillContains(new Point(0, 0)));
        Assert.False(immutable.StrokeContains(null, new Point(0, 0)));
        Assert.False(immutable.TryGetPointAtDistance(0, out _));
        Assert.False(immutable.TryGetPointAndTangentAtDistance(0, out _, out _));
    }

    [Fact]
    public void PlatformDrawingContext_DrawGeometry_Accepts_IGeometry()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var impl = new Mock<IDrawingContextImpl>();
        using var context = new PlatformDrawingContext(impl.Object, ownsImpl: false);

        IGeometry mutable = new RectangleGeometry(new Rect(0, 0, 10, 10));
        IGeometry immutable = mutable.ToImmutable();
        IGeometry empty = new GeometryGroup().ToImmutable();

        context.DrawGeometry(Brushes.Red, null, mutable);
        context.DrawGeometry(Brushes.Blue, null, immutable);
        context.DrawGeometry(Brushes.Green, null, empty);

        impl.Verify(x => x.DrawGeometry(Brushes.Red, null, It.IsAny<IGeometryImpl>()), Times.Once);
        impl.Verify(x => x.DrawGeometry(Brushes.Blue, null, It.IsAny<IGeometryImpl>()), Times.Once);
        impl.Verify(x => x.DrawGeometry(Brushes.Green, null, It.IsAny<IGeometryImpl>()), Times.Never);
    }

    [Fact]
    public void PlatformDrawingContext_PushGeometryClip_Accepts_IGeometry()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var impl = new Mock<IDrawingContextImpl>();
        using var context = new PlatformDrawingContext(impl.Object, ownsImpl: false);

        IGeometry mutable = new RectangleGeometry(new Rect(0, 0, 10, 10));
        IGeometry immutable = mutable.ToImmutable();

        using (context.PushGeometryClip(mutable))
        {
        }

        using (context.PushGeometryClip(immutable))
        {
        }

        impl.Verify(x => x.PushGeometryClip(It.IsAny<IGeometryImpl>()), Times.Exactly(2));
        impl.Verify(x => x.PopGeometryClip(), Times.Exactly(2));
    }

    [Fact]
    public void RenderDataDrawingContext_DrawGeometry_And_PushGeometryClip_Accept_IImmutableGeometry()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var rect = new RectangleGeometry(new Rect(0, 0, 20, 20));
        var immutable = rect.ToImmutable();
        var empty = new GeometryGroup().ToImmutable();

        using var renderContext = new RenderDataDrawingContext(null);
        renderContext.DrawGeometry(Brushes.Red, null, immutable);
        renderContext.DrawGeometry(Brushes.Blue, null, empty);
        using (renderContext.PushGeometryClip(immutable))
        {
            renderContext.DrawRectangle(Brushes.Green, null, new Rect(0, 0, 10, 10));
        }
        using (renderContext.PushGeometryClip(empty))
        {
        }

        var content = renderContext.GetImmediateSceneBrushContent(new VisualBrush(), null, false);
        Assert.NotNull(content);

        var replayImpl = new Mock<IDrawingContextImpl>();
        content.Render(replayImpl.Object, null);

        replayImpl.Verify(x => x.DrawGeometry(Brushes.Red, null, It.IsAny<IGeometryImpl>()), Times.Once);
        replayImpl.Verify(x => x.DrawGeometry(Brushes.Blue, null, It.IsAny<IGeometryImpl>()), Times.Never);
        replayImpl.Verify(x => x.PushGeometryClip(It.IsAny<IGeometryImpl>()), Times.Once);
        replayImpl.Verify(x => x.PopGeometryClip(), Times.Once);
    }

    [Fact]
    public void DrawingGroup_Open_Accepts_IGeometry_And_Empty_IImmutableGeometry()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var rect = new RectangleGeometry(new Rect(0, 0, 10, 10));
        IGeometry immutable = rect.ToImmutable();
        IGeometry empty = new GeometryGroup().ToImmutable();

        var group = new DrawingGroup();
        using (var context = group.Open())
        {
            using (context.PushGeometryClip(immutable))
            {
                context.DrawGeometry(Brushes.Red, null, immutable);
            }

            using (context.PushGeometryClip(empty))
            {
                context.DrawGeometry(Brushes.Blue, null, empty);
            }
        }

        Assert.Equal(2, group.Children.Count);
        var firstChild = Assert.IsType<DrawingGroup>(group.Children[0]);
        Assert.NotNull(firstChild.ClipGeometry);
        Assert.Single(firstChild.Children);

        var secondChild = Assert.IsType<DrawingGroup>(group.Children[1]);
        Assert.Null(secondChild.ClipGeometry);
        Assert.Empty(secondChild.Children);
    }

    [Fact]
    public void ImmediateDrawingContext_DrawGeometry_Draws_IImmutableGeometry()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var impl = new Mock<IDrawingContextImpl>();
        impl.Setup(x => x.Transform).Returns(Matrix.Identity);
        using var context = new ImmediateDrawingContext(impl.Object, ownsImpl: false);

        var immutable = new RectangleGeometry(new Rect(0, 0, 20, 20)).ToImmutable();
        var pen = new ImmutablePen(Brushes.Black, 2);

        context.DrawGeometry(Brushes.Red, pen, immutable);

        impl.Verify(x => x.DrawGeometry(Brushes.Red, pen, (IGeometryImpl)immutable), Times.Once);
    }

    [Fact]
    public void ImmediateDrawingContext_DrawGeometry_Skips_Invisible_Or_Empty()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var impl = new Mock<IDrawingContextImpl>();
        impl.Setup(x => x.Transform).Returns(Matrix.Identity);
        using var context = new ImmediateDrawingContext(impl.Object, ownsImpl: false);

        var immutable = new RectangleGeometry(new Rect(0, 0, 20, 20)).ToImmutable();
        var empty = new GeometryGroup().ToImmutable();

        context.DrawGeometry(null, null, immutable);
        context.DrawGeometry(null, new ImmutablePen(Brushes.Black, 0), immutable);
        context.DrawGeometry(Brushes.Red, null, empty);

        impl.Verify(x => x.DrawGeometry(It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<IGeometryImpl>()), Times.Never);
    }

    [Fact]
    public void ImmediateDrawingContext_DrawGeometry_Throws_On_Null()
    {
        var impl = new Mock<IDrawingContextImpl>();
        impl.Setup(x => x.Transform).Returns(Matrix.Identity);
        using var context = new ImmediateDrawingContext(impl.Object, ownsImpl: false);

        Assert.Throws<ArgumentNullException>(() => context.DrawGeometry(Brushes.Red, null, null!));
    }

    [Fact]
    public void ImmediateDrawingContext_PushGeometryClip_Pushes_And_Pops()
    {
        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);

        var impl = new Mock<IDrawingContextImpl>();
        impl.Setup(x => x.Transform).Returns(Matrix.Identity);
        using var context = new ImmediateDrawingContext(impl.Object, ownsImpl: false);

        var immutable = new RectangleGeometry(new Rect(0, 0, 20, 20)).ToImmutable();
        var empty = new GeometryGroup().ToImmutable();

        using (context.PushGeometryClip(immutable))
        {
        }

        using (context.PushGeometryClip(empty))
        {
        }

        impl.Verify(x => x.PushGeometryClip((IGeometryImpl)immutable), Times.Once);
        impl.Verify(x => x.PopGeometryClip(), Times.Once);
        impl.Verify(x => x.PushClip(default(Rect)), Times.Once);
        impl.Verify(x => x.PopClip(), Times.Once);
    }

    [Fact]
    public void ImmediateDrawingContext_PushGeometryClip_Throws_On_Null()
    {
        var impl = new Mock<IDrawingContextImpl>();
        impl.Setup(x => x.Transform).Returns(Matrix.Identity);
        using var context = new ImmediateDrawingContext(impl.Object, ownsImpl: false);

        Assert.Throws<ArgumentNullException>(() => context.PushGeometryClip(null!));
    }
}
