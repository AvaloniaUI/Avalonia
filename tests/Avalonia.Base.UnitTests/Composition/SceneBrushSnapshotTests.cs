using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.SceneGraph;
using Avalonia.UnitTests;
using Avalonia.Utilities;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Composition;

public class SceneBrushSnapshotTests : ScopedTestBase
{
    private readonly CompositorTestServices _services;

    public SceneBrushSnapshotTests()
    {
        _services = new CompositorTestServices();
    }

    public override void Dispose()
    {
        _services.Dispose();
        base.Dispose();
    }

    private static readonly Rect s_rect = new(0, 0, 10, 10);

    private void CommitAndRender()
    {
        _services.Compositor.Commit();
        _services.Compositor.Server.Render(false);
    }

    [Fact]
    public void DrawingBrush_ToImmutable_Does_Not_Follow_Later_Changes_To_Its_Content()
    {
        var fill = new SolidColorBrush(Colors.Red);
        var brush = new DrawingBrush(new ImageDrawing { ImageSource = new BrushImage(fill), Rect = s_rect });

        var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(brush.ToImmutable());
        fill.Color = Colors.Blue;

        var drawn = RenderAndCaptureBrush(snapshot);

        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(drawn);
        Assert.IsAssignableFrom<IImmutableBrush>(solid);
        Assert.Equal(Colors.Red, solid.Color);
    }

    [Fact]
    public void DrawingRecordingBrush_Snapshot_Of_Bound_Recording_Survives_Disposing_The_Recording()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(Brushes.Red, null, s_rect));
        var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingRecordingBrush(recording).ToImmutable());
        CommitAndRender();

        var context = CreateContext();
        snapshot.Render(context.Object, null);

        recording.Dispose();
        CommitAndRender();

        snapshot.Render(context.Object, null);

        context.Verify(x => x.DrawRectangle(
            It.IsAny<IBrush>(), It.IsAny<IPen>(),
            It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()), Times.Exactly(2));
    }

    [Fact]
    public void Immutable_Recording_Keeps_A_Nested_Snapshot_Of_Bound_Content()
    {
        var bound = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(Brushes.Red, null, s_rect));
        var snapshot = Snapshot(new DrawingRecordingBrush(bound).ToImmutable());
        using var recording = DrawingRecording.Create(ctx => ctx.DrawRectangle(snapshot, null, s_rect));

        bound.Dispose();
        CommitAndRender();

        IBrush? outer = null;
        var context = CreateContext();
        context.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, _, _, _) => outer = b);
        recording.Render(context.Object);

        var inner = RenderAndCaptureBrush(Assert.IsAssignableFrom<ISceneBrushContent>(outer));
        var fill = RenderAndCaptureBrush(Assert.IsAssignableFrom<ISceneBrushContent>(inner));
        Assert.Equal(Colors.Red, Assert.IsAssignableFrom<ISolidColorBrush>(fill).Color);
    }

    [Fact]
    public void Snapshot_Of_Bound_Recording_Does_Not_Follow_Later_Changes()
    {
        var fill = new SolidColorBrush(Colors.Red);
        var pen = new Pen(fill, 2);
        var geometry = new EllipseGeometry(s_rect);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(fill, pen, s_rect);
            ctx.DrawGeometry(fill, null, geometry);
        });
        var shape = geometry.PlatformImpl;

        var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingRecordingBrush(recording).ToImmutable());
        fill.Color = Colors.Blue;
        pen.Thickness = 20;
        geometry.Rect = new Rect(0, 0, 200, 200);
        CommitAndRender();

        var context = CreateContext();
        snapshot.Render(context.Object, null);

        Assert.Equal(new Rect(-1, -1, 12, 12), snapshot.Rect);
        context.Verify(x => x.DrawRectangle(
            It.Is<IBrush>(b => ((ImmutableSolidColorBrush)b).Color == Colors.Red),
            It.Is<IPen>(p => p is ImmutablePen && p.Thickness == 2),
            It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()), Times.Once);
        context.Verify(x => x.DrawGeometry(
            It.Is<IBrush>(b => ((ImmutableSolidColorBrush)b).Color == Colors.Red), null, shape!), Times.Once);
    }

    [Fact]
    public void Snapshot_Of_Bound_Recording_Copies_Scopes_And_Nested_Children()
    {
        using var child = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(new SolidColorBrush(Colors.Red), null, s_rect));
        var clip = new RoundedRect(new Rect(0, 0, 50, 50));
        var mask = new SolidColorBrush(Colors.White);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            using (ctx.PushClip(clip))
            using (ctx.PushOpacity(0.5))
            using (ctx.PushOpacityMask(mask, s_rect))
            using (ctx.PushGeometryClip(new EllipseGeometry(s_rect)))
            {
                ctx.DrawRecording(child, Matrix.CreateTranslation(20, 0));
                ctx.DrawRecording(child, Matrix.CreateTranslation(40, 0));
            }
        });

        var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingRecordingBrush(recording).ToImmutable());
        var context = CreateContext();
        snapshot.Render(context.Object, null);

        Assert.Equal(new Rect(20, 0, 30, 10), snapshot.Rect);
        context.Verify(x => x.PushClip(clip), Times.Once);
        context.Verify(x => x.PushOpacity(0.5, null), Times.Once);
        context.Verify(x => x.PushOpacityMask(It.IsAny<ImmutableSolidColorBrush>(), s_rect), Times.Once);
        context.Verify(x => x.PushGeometryClip(It.IsAny<IGeometryImpl>()), Times.Once);
        context.Verify(x => x.DrawRectangle(
            It.IsAny<ImmutableSolidColorBrush>(), null, It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()),
            Times.Exactly(2));
        context.Verify(x => x.PopClip(), Times.Once);
        context.Verify(x => x.PopOpacity(), Times.Once);
        context.Verify(x => x.PopOpacityMask(), Times.Once);
        context.Verify(x => x.PopGeometryClip(), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Snapshot_Of_Bound_Recording_Shares_Bitmaps_And_Custom_Operations(bool committed)
    {
        var bitmap = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var operation = new Mock<ICustomDrawOperation>();
        operation.Setup(x => x.Bounds).Returns(s_rect);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawBitmap(bitmap, 1, s_rect, s_rect);
            ctx.Custom(operation.Object);
        });
        if (committed)
        {
            recording.EnsureRegisteredForSerialization();
            CommitAndRender();
        }

        var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingRecordingBrush(recording).ToImmutable());
        recording.Dispose();
        CommitAndRender();

        // The snapshot's reference is next to the one this test owns.
        Assert.Equal(2, bitmap.RefCount);
        operation.Verify(x => x.Dispose(), Times.Never);
        snapshot.Render(CreateContext().Object, null);
        operation.Verify(x => x.Render(It.IsAny<ImmediateDrawingContext>()), Times.Once);

        snapshot.Dispose();

        Assert.Equal(1, bitmap.RefCount);
        operation.Verify(x => x.Dispose(), Times.Once);
    }

    [Fact]
    public void DrawingRecordingBrush_Content_Of_Bound_Recording_Has_Bounds_Before_Commit()
    {
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(Brushes.Red, null, s_rect));

        using var content = ((ISceneBrush)new DrawingRecordingBrush(recording)).CreateContent();

        Assert.NotNull(content);
        Assert.Equal(s_rect, content!.Rect);
    }

    [Fact]
    public void DrawingRecordingBrush_Content_Of_Bound_Recording_Paints_Before_Commit()
    {
        var fill = new SolidColorBrush(Colors.Red);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(fill, null, s_rect));

        using var content = ((ISceneBrush)new DrawingRecordingBrush(recording)).CreateContent();

        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(RenderAndCaptureBrush(content!));
        Assert.Equal(Colors.Red, solid.Color);
    }

    [Fact]
    public void DrawingBrush_Snapshot_Can_Be_Painted_On_Another_Thread()
    {
        var snapshot = Snapshot(new SolidColorBrush(Colors.Red));

        var color = default(Color);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                color = ((ISolidColorBrush)RenderAndCaptureBrush(snapshot)!).Color;
            }
            catch (Exception e)
            {
                error = e;
            }
        });
        thread.Start();
        thread.Join();

        Assert.Null(error);
        Assert.Equal(Colors.Red, color);
    }

    [Fact]
    public void DrawingBrush_Snapshot_Also_Snapshots_A_Nested_Scene_Brush()
    {
        var fill = new SolidColorBrush(Colors.Red);
        var nested = new DrawingBrush(new ImageDrawing { ImageSource = new BrushImage(fill), Rect = s_rect });
        var snapshot = Snapshot(nested);

        fill.Color = Colors.Blue;

        var inner = Assert.IsAssignableFrom<ISceneBrushContent>(RenderAndCaptureBrush(snapshot));
        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(RenderAndCaptureBrush(inner));
        Assert.Equal(Colors.Red, solid.Color);
    }

    [Fact]
    public void DrawingBrush_Snapshot_Copies_Composition_Brushes()
    {
        var solid = _services.Compositor.CreateSolidColorBrush(Colors.Red);
        var snapshot = Snapshot(solid);
        solid.Color = Colors.Blue;

        Assert.Equal(Colors.Red,
            Assert.IsType<ImmutableSolidColorBrush>(RenderAndCaptureBrush(snapshot)).Color);

        var gradient = _services.Compositor.CreateLinearGradientBrush();
        gradient.GradientStops = [new ImmutableGradientStop(0, Colors.Red), new ImmutableGradientStop(1, Colors.Lime)];
        gradient.EndPoint = RelativePoint.BottomRight;

        var linear = Assert.IsType<ImmutableLinearGradientBrush>(RenderAndCaptureBrush(Snapshot(gradient)));
        Assert.Equal(RelativePoint.BottomRight, linear.EndPoint);
        Assert.Equal([Colors.Red, Colors.Lime], linear.GradientStops.Select(x => x.Color));
    }

    [Fact]
    public void DrawingRecordingBrush_Content_Of_Bound_Recording_Survives_Disposing_The_Recording()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(Brushes.Red, null, s_rect));
        using var content = ((ISceneBrush)new DrawingRecordingBrush(recording)).CreateContent();

        recording.Dispose();
        CommitAndRender();

        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(RenderAndCaptureBrush(content!));
        Assert.Equal(Colors.Red, solid.Color);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Immutable_Recording_Rejects_Live_Scene_Brush_Content(bool asPen)
    {
        var brush = new DrawingBrush(new ImageDrawing
        {
            ImageSource = new BrushImage(new SolidColorBrush(Colors.Red)), Rect = s_rect
        });
        using var content = ((ISceneBrush)brush).CreateContent()!;

        Assert.Throws<InvalidOperationException>(() => DrawingRecording.Create(ctx =>
            ctx.DrawRectangle(asPen ? null : content, asPen ? new ImmutablePen(content) : null, s_rect)));
    }

    [Fact]
    public void Snapshot_Of_Bound_Recording_Shares_One_Copy_Of_A_Reused_Brush_And_Pen()
    {
        var fill = new SolidColorBrush(Colors.Red);
        var pen = new Pen(fill, 2);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(fill, pen, s_rect);
            ctx.DrawRectangle(fill, pen, s_rect);
        });

        using var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingRecordingBrush(recording).ToImmutable());
        var draws = RenderAndCaptureRectangles(snapshot);

        Assert.Equal(2, draws.Count);
        Assert.NotSame(fill, draws[0].Brush);
        Assert.Same(draws[0].Brush, draws[1].Brush);
        Assert.Same(draws[0].Pen, draws[1].Pen);
        Assert.Same(draws[0].Brush, draws[0].Pen!.Brush);
    }

    [Fact]
    public void Snapshot_Of_Bound_Recording_Resolves_A_Reused_Scene_Brush_Once()
    {
        var image = new BrushImage(Brushes.Red);
        var fill = new DrawingBrush(new ImageDrawing { ImageSource = image, Rect = s_rect });
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(fill, new Pen(fill, 2), s_rect);
            ctx.DrawRectangle(fill, null, s_rect);
        });
        image.DrawCount = 0;

        using var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingRecordingBrush(recording).ToImmutable());

        Assert.Equal(1, image.DrawCount);
        var draws = RenderAndCaptureRectangles(snapshot);
        Assert.Same(draws[0].Brush, draws[1].Brush);
        var nested = Assert.IsAssignableFrom<ISceneBrushContent>(draws[1].Brush);
        Assert.Equal(Colors.Red, Assert.IsAssignableFrom<ISolidColorBrush>(RenderAndCaptureBrush(nested)).Color);
    }

    [Fact]
    public void Immutable_Recording_Captures_A_Brush_And_Pen_Changed_Between_Draws()
    {
        var fill = new SolidColorBrush(Colors.Red);
        var pen = new Pen(fill, 1);
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(fill, pen, s_rect);
            fill.Color = Colors.Blue;
            pen.Thickness = 2;
            ctx.DrawRectangle(fill, pen, s_rect);
        });

        using var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingRecordingBrush(recording).ToImmutable());
        var draws = RenderAndCaptureRectangles(snapshot);

        Assert.Equal([Colors.Red, Colors.Blue], draws.Select(x => ((ISolidColorBrush)x.Brush!).Color));
        Assert.Equal([Colors.Red, Colors.Blue], draws.Select(x => ((ISolidColorBrush)x.Pen!.Brush!).Color));
        Assert.Equal([1d, 2d], draws.Select(x => x.Pen!.Thickness));
    }

    private static ISceneBrushContent Snapshot(IBrush fill) =>
        Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingBrush(new ImageDrawing { ImageSource = new BrushImage(fill), Rect = s_rect }).ToImmutable());

    private static Mock<IDrawingContextImpl> CreateContext()
    {
        var context = new Mock<IDrawingContextImpl>();
        context.Setup(x => x.Transform).Returns(Matrix.Identity);
        return context;
    }

    private static IBrush? RenderAndCaptureBrush(ISceneBrushContent content) =>
        RenderAndCaptureRectangles(content).LastOrDefault().Brush;

    private static List<(IBrush? Brush, IPen? Pen)> RenderAndCaptureRectangles(ISceneBrushContent content)
    {
        var context = CreateContext();
        var captured = new List<(IBrush?, IPen?)>();
        context.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, p, _, _) => captured.Add((b, p)));

        content.Render(context.Object, null);
        return captured;
    }

    /// <summary>Fills its destination with the given brush.</summary>
    private sealed class BrushImage(IBrush brush) : IImage
    {
        public int DrawCount { get; set; }

        public Size Size => new(10, 10);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
            DrawCount++;
            context.DrawRectangle(brush, null, destRect);
        }
    }

    [Fact]
    public void Dropped_Snapshot_Disposes_Its_Custom_Operations()
    {
        var operation = new Mock<ICustomDrawOperation>();
        operation.Setup(x => x.Bounds).Returns(s_rect);

        CreateAndDropSnapshot(operation.Object);
        GC.Collect();
        GC.WaitForPendingFinalizers();

        operation.Verify(x => x.Dispose(), Times.Once);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CreateAndDropSnapshot(ICustomDrawOperation operation)
    {
        var drawing = new ImageDrawing { ImageSource = new CustomImage(operation), Rect = s_rect };
        new DrawingBrush(drawing).ToImmutable();
    }

    private sealed class CustomImage(ICustomDrawOperation operation) : IImage
    {
        public Size Size => s_rect.Size;

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) => context.Custom(operation);
    }

    [Fact]
    public void Snapshot_Disposed_While_It_Is_Drawn_Keeps_Its_Content_Until_The_End()
    {
        ISceneBrushContent? snapshot = null;
        var first = new Mock<ICustomDrawOperation>();
        var second = new Mock<ICustomDrawOperation>();
        first.Setup(x => x.Bounds).Returns(s_rect);
        second.Setup(x => x.Bounds).Returns(s_rect);
        first.Setup(x => x.Render(It.IsAny<ImmediateDrawingContext>())).Callback(() => snapshot!.Dispose());
        second.Setup(x => x.Render(It.IsAny<ImmediateDrawingContext>()))
            .Callback(() => second.Verify(x => x.Dispose(), Times.Never));
        var drawing = new DrawingGroup
        {
            Children =
            {
                new ImageDrawing { ImageSource = new CustomImage(first.Object), Rect = s_rect },
                new ImageDrawing { ImageSource = new CustomImage(second.Object), Rect = s_rect }
            }
        };
        snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(new DrawingBrush(drawing).ToImmutable());
        var impl = new Mock<IDrawingContextImpl>();
        impl.SetupProperty(x => x.Transform, Matrix.Identity);

        snapshot.Render(impl.Object, null);

        second.Verify(x => x.Render(It.IsAny<ImmediateDrawingContext>()), Times.Once);
        second.Verify(x => x.Dispose(), Times.Once);
    }
}
