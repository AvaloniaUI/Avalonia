using System;
using System.Linq;
using System.Threading;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.UnitTests;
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
    public void Immutable_Recording_Rejects_A_Nested_Snapshot_Of_Bound_Content()
    {
        using var bound = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(Brushes.Red, null, s_rect));

        Assert.Throws<InvalidOperationException>(() =>
        {
            var inner = new DrawingRecordingBrush(bound).ToImmutable();
            var outer = new DrawingBrush(new ImageDrawing { ImageSource = new BrushImage(inner), Rect = s_rect });
            using var _ = DrawingRecording.Create(ctx => ctx.DrawRectangle(outer, null, s_rect));
        });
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

    private static ISceneBrushContent Snapshot(IBrush fill) =>
        Assert.IsAssignableFrom<ISceneBrushContent>(
            new DrawingBrush(new ImageDrawing { ImageSource = new BrushImage(fill), Rect = s_rect }).ToImmutable());

    private static Mock<IDrawingContextImpl> CreateContext()
    {
        var context = new Mock<IDrawingContextImpl>();
        context.Setup(x => x.Transform).Returns(Matrix.Identity);
        return context;
    }

    private static IBrush? RenderAndCaptureBrush(ISceneBrushContent content)
    {
        var context = CreateContext();
        IBrush? captured = null;
        context.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, _, _, _) => captured = b);

        content.Render(context.Object, null);
        return captured;
    }

    /// <summary>Fills its destination with the given brush.</summary>
    private sealed class BrushImage(IBrush brush) : IImage
    {
        public Size Size => new(10, 10);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) =>
            context.DrawRectangle(brush, null, destRect);
    }
}
