using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Drawing;
using Avalonia.Rendering.SceneGraph;
using Avalonia.UnitTests;
using Avalonia.Utilities;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Composition;

public class CompositorBoundDrawingRecordingTests : ScopedTestBase
{
    // Constructed after the ScopedTestBase constructor has replaced the locator;
    // a field initializer would run first and its service registrations would be
    // discarded, leaving locator-dependent members (e.g. geometries) unresolvable.
    private readonly CompositorTestServices _services;

    public CompositorBoundDrawingRecordingTests()
    {
        _services = new CompositorTestServices();
    }

    public override void Dispose()
    {
        _services.Dispose();
        base.Dispose();
    }

    private void ForceCommitAndRender()
    {
        _services.Compositor.Commit();
        _services.Compositor.Server.Render(false);
    }

    [Fact]
    public void Create_With_Compositor_Returns_NonNull()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.NotNull(recording);
        Assert.False(recording.IsDisposed);
        Assert.Same(_services.Compositor, recording.Compositor);
        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_Bounds_Available_Before_Commit()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        // Bounds are computed from the client-side stream and are valid
        // as soon as the record delegate returns - no compositor commit required.
        var bounds = recording.Bounds;
        Assert.Equal(new Rect(10, 10, 100, 50), bounds);
        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_Bounds_Unchanged_By_Commit()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        var boundsBefore = recording.Bounds;
        ForceCommitAndRender();
        var boundsAfter = recording.Bounds;

        Assert.Equal(boundsBefore, boundsAfter);
        Assert.Equal(new Rect(10, 10, 100, 50), boundsAfter);
        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_Empty_Recording_Has_Default_Bounds()
    {
        var recording = DrawingRecording.Create(_services.Compositor, _ => { });

        Assert.Equal(default, recording.Bounds);
        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_HitTest_Works()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.True(recording.HitTest(new Point(50, 30)));
        Assert.False(recording.HitTest(new Point(0, 0)));
        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_Geometry_HitTest_Works()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        Assert.True(recording.HitTest(new RectangleGeometry(new Rect(40, 20, 20, 20))) > IntersectionResult.Empty);
        Assert.False(recording.HitTest(new RectangleGeometry(new Rect(200, 200, 20, 20))) > IntersectionResult.Empty);
        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_Supports_Mutable_Brush()
    {
        var brush = new SolidColorBrush(Colors.Red);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(brush, null, new Rect(0, 0, 100, 100));
        });

        Assert.NotNull(recording);
        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_DrawRecording_Into_RenderDataContext()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Blue, null, new Rect(0, 0, 50, 50));
        });

        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(recording);
        var result = outerCtx.GetRenderResults();

        Assert.NotNull(result);
        recording.Dispose();
    }

    [Fact]
    public void Nested_Recording_Resources_Managed_By_Parent()
    {
        var brush = new SolidColorBrush(Colors.Red);

        var inner = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(brush, null, new Rect(0, 0, 50, 50));
        });

        // Draw the inner recording into an outer context — this should register
        // a CompositionRenderDataResourceRef on the outer CompositionRenderData.
        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(inner);
        var outerRenderData = outerCtx.GetRenderResults();

        Assert.NotNull(outerRenderData);

        // Disposing the inner recording should NOT fully release resources
        // because the outer context holds a ref via the resource wrapper.
        inner.Dispose();

        // The outer render data should still be functional.
        ForceCommitAndRender();

        // Now dispose the outer render data — this releases the wrapper's ref,
        // which should be the final ref, completing cleanup.
        outerRenderData!.Dispose();
    }

    [Fact]
    public void Nested_Recording_Survives_Recording_Disposal()
    {
        var inner = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Green, null, new Rect(5, 5, 40, 40));
        });

        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(inner);
        var outerRenderData = outerCtx.GetRenderResults()!;

        // Dispose inner first — outer still holds a ref.
        inner.Dispose();

        // Commit and render should succeed without threading issues.
        ForceCommitAndRender();

        var bounds = outerRenderData.Server.Bounds?.ToRect();
        Assert.NotNull(bounds);
        Assert.Equal(new Rect(5, 5, 40, 40), bounds);

        outerRenderData.Dispose();
    }

    [Fact]
    public void Same_Recording_Drawn_Multiple_Times_Increments_RefCount()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Blue, null, new Rect(0, 0, 10, 10));
        });

        // Draw the same recording twice into the outer context.
        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(recording);
        outerCtx.DrawRecording(recording);
        var outerRenderData = outerCtx.GetRenderResults()!;

        // Dispose the outer — two wrappers release two refs.
        outerRenderData.Dispose();

        // The original recording should still be alive (it holds the original ref).
        Assert.False(recording.IsDisposed);
        Assert.NotEqual(default, recording.Bounds);

        recording.Dispose();
    }

    [Fact]
    public void Nested_Recording_Survives_Server_Stream_Reset()
    {
        // The server disposes a deserialized stream's disposable resources when
        // new content arrives; a nested recording's render data must not be
        // among them, or a shared child would die with the first parent update.
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 50, 50));
        });

        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(recording);
        var outerRenderData = outerCtx.GetRenderResults()!;

        ForceCommitAndRender();

        // A second reference to the same recording, committed after the first,
        // makes the render thread reset and re-deserialize server streams.
        using var outerCtx2 = new RenderDataDrawingContext(_services.Compositor);
        outerCtx2.DrawRecording(recording);
        var outerRenderData2 = outerCtx2.GetRenderResults()!;

        ForceCommitAndRender();

        outerRenderData.Dispose();
        outerRenderData2.Dispose();
        recording.Dispose();
    }

    [Fact]
    public void Client_Bounds_Read_The_Live_Pen_Synchronously()
    {
        var pen = new Pen(Brushes.Black, 10);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawLine(pen, new Point(0, 50), new Point(100, 50)));

        // The server pen shadow is not populated until the first commit
        // applies; the synchronous client bounds must come from the live pen.
        Assert.Equal(new Rect(0, 45, 100, 10), recording.Bounds);
        recording.Dispose();
    }

    [Fact]
    public void Server_Bounds_Follow_The_Server_Pen_Shadow()
    {
        var pen = new Pen(Brushes.Black, 4);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(null, pen, new Rect(10, 10, 100, 50)));

        Assert.Equal(new Rect(8, 8, 104, 54), recording.Bounds);

        // Server data only serializes once the recording is referenced.
        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(recording);
        using var outerRenderData = outerCtx.GetRenderResults()!;

        ForceCommitAndRender();
        var server = recording.ServerRenderData!;
        Assert.Equal(new Rect(8, 8, 104, 54), server.Bounds?.ToRect());

        // A pen mutation is visible to the client immediately, but the server
        // bounds derive from the server pen shadow and only move once a commit
        // applies the change — they never read the UI-thread-affine pen. This
        // is what keeps animated pen thickness rendering with correct bounds.
        pen.Thickness = 20;
        Assert.Equal(new Rect(0, 0, 120, 70), recording.Bounds);
        Assert.Equal(new Rect(8, 8, 104, 54), server.Bounds?.ToRect());

        ForceCommitAndRender();
        Assert.Equal(new Rect(0, 0, 120, 70), server.Bounds?.ToRect());

        recording.Dispose();
    }

    [Fact]
    public void Server_Bounds_Do_Not_Touch_UI_Thread_Affine_Pens()
    {
        var pen = new Pen(Brushes.Black, 4);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(null, pen, new Rect(10, 10, 100, 50));
            ctx.DrawEllipse(null, pen, new Rect(0, 0, 20, 20));
            ctx.DrawLine(pen, new Point(0, 100), new Point(100, 100));
        });

        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(recording, Matrix.CreateTranslation(5, 5));
        var outerRenderData = outerCtx.GetRenderResults()!;

        ForceCommitAndRender();

        // The server bounds pass runs on the render thread. Evaluating it from
        // a worker thread must not throw: every node, including the nested
        // recording node, answers from server-side data and resource shadows.
        // A dedicated thread (not an awaited task) keeps the rest of the test
        // on this dispatcher thread, which the disposals below verify against.
        LtrbRect? bounds = null;
        Exception? error = null;
        var worker = new Thread(() =>
        {
            try
            {
                bounds = outerRenderData.Server.Bounds;
            }
            catch (Exception e)
            {
                error = e;
            }
        });
        worker.Start();
        worker.Join();

        Assert.Null(error);
        Assert.Equal(new Rect(1, 1, 116, 106), bounds?.ToRect());

        outerRenderData.Dispose();
        recording.Dispose();
    }

    [Fact]
    public void Disposed_Compositor_Bound_Recording_Throws()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        recording.Dispose();
        Assert.True(recording.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => recording.Bounds);
    }

    [Fact]
    public void Immutable_Recording_Renders_Via_PlatformDrawingContext()
    {
        var mockImpl = new Mock<IDrawingContextImpl>();
        mockImpl.Setup(x => x.Transform).Returns(Matrix.Identity);

        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 100, 50));
        });

        using var platformCtx = new PlatformDrawingContext(mockImpl.Object, false);
        platformCtx.DrawRecording(recording);

        mockImpl.Verify(x => x.DrawRectangle(
            It.IsAny<IBrush>(), It.IsAny<IPen>(),
            It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()), Times.Once);
    }

    [Fact]
    public void Compositor_Bound_Recording_Renders_Via_PlatformDrawingContext()
    {
        var mockImpl = new Mock<IDrawingContextImpl>();
        mockImpl.Setup(x => x.Transform).Returns(Matrix.Identity);

        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 100, 50));
        });

        using var platformCtx = new PlatformDrawingContext(mockImpl.Object, false);
        platformCtx.DrawRecording(recording);

        mockImpl.Verify(x => x.DrawRectangle(
            It.IsAny<IBrush>(), It.IsAny<IPen>(),
            It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()), Times.Once);

        recording.Dispose();
    }

    [Fact]
    public void Compositor_Bound_Recording_Renders_Mutable_Brush_Via_PlatformDrawingContext_Before_Commit()
    {
        var mockImpl = new Mock<IDrawingContextImpl>();
        mockImpl.Setup(x => x.Transform).Returns(Matrix.Identity);
        IBrush? drawn = null;
        mockImpl.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, _, _, _) => drawn = b);

        var brush = new SolidColorBrush(Colors.Red);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(brush, null, new Rect(0, 0, 100, 50));
        });

        using (var platformCtx = new PlatformDrawingContext(mockImpl.Object, false))
            platformCtx.DrawRecording(recording);

        var solid = Assert.IsAssignableFrom<ISolidColorBrush>(drawn);
        Assert.Equal(Colors.Red, solid.Color);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Immediate_Drawing_Continues_After_A_Throwing_Custom_Operation(bool bound, bool nested)
    {
        var operation = new Mock<ICustomDrawOperation>();
        operation.Setup(x => x.Render(It.IsAny<ImmediateDrawingContext>()))
            .Callback<ImmediateDrawingContext>(ctx =>
            {
                ctx.PushClip(new Rect(0, 0, 5, 5));
                throw new InvalidOperationException("render failed");
            });

        void Record(DrawingContext ctx)
        {
            using (ctx.PushClip(new Rect(0, 0, 50, 50)))
                ctx.Custom(operation.Object);
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        }

        // The child of a nested recording is immutable, so both ways of replaying a child are covered.
        using var child = nested ? DrawingRecording.Create(Record) : null;
        Action<DrawingContext> content = child != null
            ? ctx => ctx.DrawRecording(child, Matrix.CreateTranslation(20, 0))
            : Record;
        using var recording = bound
            ? DrawingRecording.Create(_services.Compositor, content)
            : DrawingRecording.Create(content);

        var transform = Matrix.Identity;
        var impl = new Mock<IDrawingContextImpl>();
        impl.SetupProperty(x => x.Transform, transform);
        using (var platformCtx = new PlatformDrawingContext(impl.Object, false))
            platformCtx.DrawRecording(recording, Matrix.CreateTranslation(5, 0));

        Assert.Equal(transform, impl.Object.Transform);
        operation.Verify(x => x.Render(It.IsAny<ImmediateDrawingContext>()), Times.Once);
        impl.Verify(x => x.PopClip(), Times.Exactly(2));
        impl.Verify(x => x.DrawRectangle(
            It.IsAny<IBrush>(), It.IsAny<IPen>(),
            It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()), Times.Once);
    }

    [Fact]
    public void Compositor_Replay_Passes_On_Exceptions_Of_Custom_Operations()
    {
        // The compositor has to see these itself, since they include a lost graphics context.
        var operation = new Mock<ICustomDrawOperation>();
        operation.Setup(x => x.Render(It.IsAny<ImmediateDrawingContext>())).Throws<InvalidOperationException>();
        using var recording = DrawingRecording.Create(ctx => ctx.Custom(operation.Object));
        var impl = new Mock<IDrawingContextImpl>();
        impl.SetupProperty(x => x.Transform, Matrix.Identity);

        Assert.Throws<InvalidOperationException>(() => recording.Render(impl.Object));
    }

    private static List<(IBrush? Brush, IPen? Pen)> DrawImmediately(DrawingRecording recording) =>
        DrawImmediately(impl =>
        {
            using var platformCtx = new PlatformDrawingContext(impl, false);
            platformCtx.DrawRecording(recording);
        });

    private static List<(IBrush? Brush, IPen? Pen)> DrawImmediately(Action<IDrawingContextImpl> draw)
    {
        var drawn = new List<(IBrush?, IPen?)>();
        var mockImpl = new Mock<IDrawingContextImpl>();
        mockImpl.Setup(x => x.Transform).Returns(Matrix.Identity);
        mockImpl.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, p, _, _) => drawn.Add((b, p)));

        draw(mockImpl.Object);

        return drawn;
    }

    [Fact]
    public void Immediate_Drawing_Uses_The_Recorded_Pen_Before_Commit()
    {
        var pen = new Pen(new SolidColorBrush(Colors.Red), 4);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(null, pen, new Rect(0, 0, 100, 50));
        });

        var drawn = Assert.Single(DrawImmediately(recording)).Pen;

        Assert.Equal(4, drawn!.Thickness);
        Assert.Equal(Colors.Red, Assert.IsAssignableFrom<ISolidColorBrush>(drawn.Brush).Color);
    }

    [Fact]
    public void Immediate_Drawing_Follows_A_Brush_Change_Before_The_Next_Commit()
    {
        var brush = new SolidColorBrush(Colors.Red);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(brush, null, new Rect(0, 0, 100, 50));
        });
        ForceCommitAndRender();

        brush.Color = Colors.Blue;

        var drawn = Assert.Single(DrawImmediately(recording)).Brush;
        Assert.Equal(Colors.Blue, Assert.IsAssignableFrom<ISolidColorBrush>(drawn).Color);
    }

    [Fact]
    public void Immediate_Drawing_Includes_A_Nested_Compositor_Bound_Child_Before_Commit()
    {
        using var child = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        using var parent = DrawingRecording.Create(_services.Compositor, ctx => ctx.DrawRecording(child));

        Assert.Single(DrawImmediately(parent));
    }

    [Fact]
    public void Immediate_Drawing_Uses_The_Client_Value_Of_A_Composition_Brush_Before_Commit()
    {
        var brush = _services.Compositor.CreateSolidColorBrush(Colors.Red);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(brush, null, new Rect(0, 0, 10, 10));
        });

        var drawn = Assert.Single(DrawImmediately(recording)).Brush;
        Assert.Equal(Colors.Red, Assert.IsAssignableFrom<ISolidColorBrush>(drawn).Color);
    }

    [Fact]
    public void Compositor_Bound_Geometry_Bounds_Available_Before_Commit()
    {
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawGeometry(Brushes.Red, null, new EllipseGeometry(new Rect(0, 0, 100, 100)));
        });

        Assert.Equal(new Rect(0, 0, 100, 100), recording.Bounds);
    }

    [Fact]
    public void Compositor_Bound_Geometry_HitTest_Works_Before_Commit()
    {
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawGeometry(Brushes.Red, null, new EllipseGeometry(new Rect(0, 0, 100, 100)));
        });

        Assert.True(recording.HitTest(new Point(50, 50)));
    }

    [Fact]
    public void Compositor_Bound_Geometry_Clip_Excludes_Points_Outside_It_Before_Commit()
    {
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            using (ctx.PushGeometryClip(new EllipseGeometry(new Rect(0, 0, 10, 10))))
                ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 100, 100));
        });

        Assert.True(recording.HitTest(new Point(5, 5)));
        Assert.False(recording.HitTest(new Point(90, 90)));
    }

    [Fact]
    public void Compositor_Bound_Bounds_Follow_A_Geometry_Change_Before_The_Next_Commit()
    {
        var geometry = new EllipseGeometry(new Rect(0, 0, 100, 100));
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawGeometry(Brushes.Red, null, geometry);
        });
        ForceCommitAndRender();

        geometry.Rect = new Rect(0, 0, 200, 200);

        Assert.Equal(new Rect(0, 0, 200, 200), recording.Bounds);
    }

    [Fact]
    public void Immutable_Recording_Embeds_In_Compositor_Context()
    {
        var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 50, 50));
        });

        using var outerCtx = new RenderDataDrawingContext(_services.Compositor);
        outerCtx.DrawRecording(recording);
        var result = outerCtx.GetRenderResults();

        Assert.NotNull(result);
    }

    [Fact]
    public void Immutable_Create_Throws_On_Compositor_Bound_Child()
    {
        var child = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        // An immutable recording would neither retain nor track compositor-bound
        // content, so referencing it must fail fast.
        Assert.Throws<InvalidOperationException>(() => DrawingRecording.Create(ctx =>
        {
            ctx.DrawRecording(child);
        }));

        child.Dispose();
    }

    [Fact]
    public void Immutable_Create_Snapshots_A_Scene_Brush_With_Compositor_Bound_Source()
    {
        var fill = new SolidColorBrush(Colors.Red);
        var source = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(fill, null, new Rect(0, 0, 8, 8));
        });
        var brush = new DrawingRecordingBrush(source);

        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(brush, null, new Rect(0, 0, 100, 100));
        });
        fill.Color = Colors.Blue;
        source.Dispose();
        ForceCommitAndRender();

        var content = Assert.IsAssignableFrom<ISceneBrushContent>(Assert.Single(DrawImmediately(recording)).Brush);
        var drawn = Assert.Single(DrawImmediately(x => content.Render(x, null))).Brush;
        Assert.Equal(Colors.Red, Assert.IsAssignableFrom<ISolidColorBrush>(drawn).Color);
    }

    [Fact]
    public void Server_Tracks_Resources_Inside_Opacity_Mask_Scope()
    {
        var pen = new Pen(new SolidColorBrush(Colors.Red), 2);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            using (ctx.PushOpacityMask(Brushes.White, new Rect(0, 0, 200, 200)))
                ctx.DrawLine(pen, new Point(0, 100), new Point(100, 100));
        });

        recording.EnsureRegisteredForSerialization();
        ForceCommitAndRender();

        var server = recording.ServerRenderData;
        Assert.NotNull(server);
        var boundsBefore = server!.Bounds;

        // The pen lives inside the opacity-mask scope. The server render data must
        // observe it so the cached server bounds invalidate when it changes.
        pen.Thickness = 20;
        ForceCommitAndRender();

        Assert.NotEqual(boundsBefore, server.Bounds);

        recording.Dispose();
    }

    [Fact]
    public void Parent_Bounds_Include_Nested_Compositor_Bound_Child_Before_Commit()
    {
        var child = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        var parent = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRecording(child);
        });

        // Parent bounds must reflect the nested child's bounds without waiting
        // for a compositor commit.
        Assert.Equal(new Rect(10, 10, 100, 50), parent.Bounds);
        Assert.True(parent.HitTest(new Point(50, 30)));

        parent.Dispose();
        child.Dispose();
    }

    [Fact]
    public void Parent_Retains_Compositor_Bound_Child_After_External_Dispose()
    {
        var child = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(10, 10, 100, 50));
        });

        var parent = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRecording(child);
        });

        // External owner disposes the child before the parent commits.
        child.Dispose();

        // Parent must still report the correct bounds and hit-test through
        // its retained refcount on the child's render data.
        Assert.Equal(new Rect(10, 10, 100, 50), parent.Bounds);
        Assert.True(parent.HitTest(new Point(50, 30)));

        parent.Dispose();
    }

    [Fact]
    public void Compositor_Bound_Child_Shared_Across_Multiple_Parents()
    {
        var child = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        var parent1 = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRecording(child);
        });
        var parent2 = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRecording(child);
        });

        // Dispose child and one parent.
        child.Dispose();
        parent1.Dispose();

        // Remaining parent still has a live reference.
        Assert.Equal(new Rect(0, 0, 10, 10), parent2.Bounds);
        Assert.True(parent2.HitTest(new Point(5, 5)));

        parent2.Dispose();
    }

    [Fact]
    public void DrawRecording_Throws_On_Disposed_Recording()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        recording.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
        {
            using var _ = DrawingRecording.Create(_services.Compositor, ctx =>
            {
                ctx.DrawRecording(recording);
            });
        });
    }

    [Fact]
    public void DrawRecording_With_Matrix_Throws_On_Disposed_Recording()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        recording.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
        {
            using var _ = DrawingRecording.Create(_services.Compositor, ctx =>
            {
                ctx.DrawRecording(recording, Matrix.CreateTranslation(5, 5));
            });
        });
    }

    [Fact]
    public void Compositor_Bound_GetBounds_With_Matrix_Works_Before_Commit()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        Assert.Equal(
            new Rect(100, 200, 10, 10),
            recording.GetBounds(Matrix.CreateTranslation(100, 200)));

        recording.Dispose();
    }

    [Fact]
    public void BoundsChanged_Throws_On_Immutable_Recording()
    {
        using var recording = DrawingRecording.Create(ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        Assert.Throws<InvalidOperationException>(() =>
        {
            recording.BoundsChanged += (_, _) => { };
        });
    }

    [Fact]
    public void BoundsChanged_Throws_On_Disposed_Recording()
    {
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });
        recording.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
        {
            recording.BoundsChanged += (_, _) => { };
        });
    }

    [Fact]
    public void BoundsChanged_Does_Not_Fire_When_Bounds_Stable()
    {
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        int fired = 0;
        recording.BoundsChanged += (_, _) => fired++;

        ForceCommitAndRender();
        ForceCommitAndRender();

        Assert.Equal(0, fired);
    }

    [Fact]
    public void BoundsChanged_Fires_When_Pen_Thickness_Animated()
    {
        var pen = new Pen(Brushes.Black, 2);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(null, pen, new Rect(10, 10, 100, 50));
        });

        var fired = new List<Rect>();
        recording.BoundsChanged += (_, bounds) => fired.Add(bounds);

        // Commit once with no changes — event should not fire.
        ForceCommitAndRender();
        Assert.Empty(fired);

        // Mutate the pen: thickness 2 → 20; bounds inflate by (20-2)/2 = 9 on each side.
        pen.Thickness = 20;
        ForceCommitAndRender();

        Assert.Single(fired);
    }

    [Fact]
    public void BoundsChanged_Unsubscribe_Stops_Notifications()
    {
        var pen = new Pen(Brushes.Black, 2);
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(null, pen, new Rect(10, 10, 100, 50));
        });

        int fired = 0;
        EventHandler<Rect> handler = (_, _) => fired++;
        recording.BoundsChanged += handler;

        pen.Thickness = 20;
        ForceCommitAndRender();
        Assert.Equal(1, fired);

        recording.BoundsChanged -= handler;

        pen.Thickness = 30;
        ForceCommitAndRender();
        Assert.Equal(1, fired);
    }

    [Fact]
    public void BoundsChanged_Dispose_Cleans_Up_Subscription()
    {
        var pen = new Pen(Brushes.Black, 2);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(null, pen, new Rect(10, 10, 100, 50));
        });

        int fired = 0;
        recording.BoundsChanged += (_, _) => fired++;

        recording.Dispose();

        // Mutation + commit after dispose must not invoke the handler.
        pen.Thickness = 30;
        ForceCommitAndRender();

        Assert.Equal(0, fired);
    }

    [Fact]
    public void Create_Closes_Scopes_Left_Open_By_The_Record_Delegate()
    {
        using var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.PushOpacity(0.5);
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        });

        Assert.Equal(new Rect(0, 0, 10, 10), recording.Bounds);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Client_And_Server_Bounds_Of_A_Transformed_Child_Match(bool rotated, bool pushTransform)
    {
        var transform = Matrix.CreateScale(100, 100) *
            (rotated ? Matrix.CreateRotation(Math.PI / 4) : Matrix.Identity);
        using var child = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0.25, 0.25, 0.5, 0.5));
            ctx.DrawRectangle(Brushes.Red, null, new Rect(5.25, 5.25, 0.5, 0.5));
        });
        using var parent = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            if (pushTransform)
            {
                using (ctx.PushTransform(transform))
                    ctx.DrawRecording(child);
            }
            else
                ctx.DrawRecording(child, transform);
        });

        parent.EnsureRegisteredForSerialization();
        ForceCommitAndRender();

        if (!rotated)
            Assert.Equal(new Rect(25, 25, 550, 550), parent.Bounds);
        Assert.Equal(parent.Bounds, parent.ServerRenderData!.Bounds?.ToRect());
    }

    public enum ImmutableImageBrushUse
    {
        Brush,
        Pen,
        OpacityMask
    }

    [Theory]
    [InlineData(ImmutableImageBrushUse.Brush, true)]
    [InlineData(ImmutableImageBrushUse.Pen, true)]
    [InlineData(ImmutableImageBrushUse.OpacityMask, true)]
    [InlineData(ImmutableImageBrushUse.Brush, false)]
    [InlineData(ImmutableImageBrushUse.Pen, false)]
    [InlineData(ImmutableImageBrushUse.OpacityMask, false)]
    public void Recording_Keeps_The_Bitmap_Of_An_Immutable_Image_Brush(ImmutableImageBrushUse use, bool commit)
    {
        var impl = RefCountable.Create(Mock.Of<IBitmapImpl>());
        var bitmap = new Bitmap(impl);
        var brush = new ImageBrush(bitmap).ToImmutable();
        var pen = new ImmutablePen(brush, 2);
        var rect = new Rect(0, 0, 10, 10);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
        {
            // Repeated uses of one brush share one reference to the bitmap.
            for (var i = 0; i < 2; i++)
            {
                switch (use)
                {
                    case ImmutableImageBrushUse.Brush:
                        ctx.DrawRectangle(brush, null, rect);
                        break;
                    case ImmutableImageBrushUse.Pen:
                        ctx.DrawRectangle(null, pen, rect);
                        break;
                    case ImmutableImageBrushUse.OpacityMask:
                        using (ctx.PushOpacityMask(brush, rect))
                            ctx.DrawRectangle(Brushes.Red, null, rect);
                        break;
                }
            }
        });

        bitmap.Dispose();
        Assert.Equal(2, impl.RefCount);

        IBrush? drawn = null;
        var context = new Mock<IDrawingContextImpl>();
        context.SetupProperty(x => x.Transform, Matrix.Identity);
        context.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((b, p, _, _) => drawn ??= b ?? p?.Brush);
        context.Setup(x => x.PushOpacityMask(It.IsAny<IBrush>(), It.IsAny<Rect>()))
            .Callback<IBrush, Rect>((b, _) => drawn = b);

        using (var platformCtx = new PlatformDrawingContext(context.Object, false))
            platformCtx.DrawRecording(recording);
        Assert.Same(impl.Item, Assert.IsAssignableFrom<IImageBrush>(drawn).Source?.GetBitmap());

        if (commit)
        {
            recording.EnsureRegisteredForSerialization();
            ForceCommitAndRender();
            drawn = null;
            recording.ServerRenderData!.Render(context.Object);
            Assert.Same(impl.Item, Assert.IsAssignableFrom<IImageBrush>(drawn).Source?.GetBitmap());
        }

        recording.Dispose();
        ForceCommitAndRender();
        ForceCommitAndRender();
        Assert.Equal(1, impl.RefCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recording_Brush_Drawn_Immediately_Continues_After_A_Throwing_Custom_Operation(bool bound)
    {
        var operation = new Mock<ICustomDrawOperation>();
        operation.Setup(x => x.Bounds).Returns(new Rect(0, 0, 10, 10));
        operation.Setup(x => x.Render(It.IsAny<ImmediateDrawingContext>())).Throws<InvalidOperationException>();

        void Record(DrawingContext ctx)
        {
            ctx.Custom(operation.Object);
            ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10));
        }

        using var recording = bound
            ? DrawingRecording.Create(_services.Compositor, Record)
            : DrawingRecording.Create(Record);
        using var content = ((ISceneBrush)new DrawingRecordingBrush(recording)).CreateContent()!;
        var impl = new Mock<IDrawingContextImpl>();
        impl.SetupProperty(x => x.Transform, Matrix.Identity);

        content.Render(impl.Object, null);

        impl.Verify(x => x.DrawRectangle(
            It.IsAny<IBrush>(), It.IsAny<IPen>(),
            It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()), Times.Once);
    }

    public enum Reading
    {
        Draw,
        HitTestPoint,
        HitTestGeometry,
        Bounds,
        TransformedBounds
    }

    public static MatrixTheoryData<bool, Reading> Readings => new([false, true], Enum.GetValues<Reading>());

    [Theory]
    [MemberData(nameof(Readings))]
    public void Recording_Disposed_While_It_Is_Read_Keeps_Its_Content_Until_The_End(bool bound, Reading reading)
    {
        DrawingRecording? recording = null;
        var first = new Mock<ICustomDrawOperation>();
        var second = new Mock<ICustomDrawOperation>();
        var secondDisposed = false;
        var usesOfSecond = new List<bool>();
        SetupUse(first, () => recording?.Dispose());
        SetupUse(second, () => usesOfSecond.Add(secondDisposed));
        second.Setup(x => x.Dispose()).Callback(() => secondDisposed = true);

        void Record(DrawingContext ctx)
        {
            ctx.Custom(first.Object);
            ctx.Custom(second.Object);
        }

        recording = bound
            ? DrawingRecording.Create(_services.Compositor, Record)
            : DrawingRecording.Create(Record);
        usesOfSecond.Clear();

        switch (reading)
        {
            case Reading.Draw:
                using (var context = new PlatformDrawingContext(CreateImpl(), false))
                    context.DrawRecording(recording);
                break;
            case Reading.HitTestPoint:
                recording.HitTest(new Point(1, 1));
                break;
            case Reading.HitTestGeometry:
                recording.HitTest(new RectangleGeometry(new Rect(0, 0, 5, 5)));
                break;
            case Reading.Bounds:
                _ = recording.Bounds;
                break;
            case Reading.TransformedBounds:
                recording.GetBounds(Matrix.CreateScale(2, 2));
                break;
        }

        Assert.NotEmpty(usesOfSecond);
        Assert.DoesNotContain(true, usesOfSecond);
        first.Verify(x => x.Dispose(), Times.Once);
        second.Verify(x => x.Dispose(), Times.Once);

        static void SetupUse(Mock<ICustomDrawOperation> operation, Action use)
        {
            operation.Setup(x => x.Bounds).Callback(use).Returns(new Rect(0, 0, 10, 10));
            operation.Setup(x => x.HitTest(It.IsAny<Point>())).Callback(use).Returns(false);
            operation.Setup(x => x.HitTest(It.IsAny<Geometry>())).Callback(use).Returns(IntersectionResult.Empty);
            operation.Setup(x => x.Render(It.IsAny<ImmediateDrawingContext>())).Callback(use);
        }

        static IDrawingContextImpl CreateImpl()
        {
            var impl = new Mock<IDrawingContextImpl>();
            impl.SetupProperty(x => x.Transform, Matrix.Identity);
            return impl.Object;
        }
    }

    private sealed class CountingOperation : ICustomDrawOperation
    {
        public int DisposeCount;

        public Rect Bounds => new(0, 0, 10, 10);

        public void Dispose() => Interlocked.Increment(ref DisposeCount);

        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);

        public bool HitTest(Point p) => true;

        public void Render(ImmediateDrawingContext context)
        {
        }
    }

    [Fact]
    public void Recording_Read_By_Two_Threads_Is_Released_Exactly_Once()
    {
        var operation = new CountingOperation();
        var recording = DrawingRecording.Create(_services.Compositor, ctx => ctx.Custom(operation));
        Exception? error = null;

        void Read()
        {
            try
            {
                for (var i = 0; i < 200_000; i++)
                    recording.HitTest(new Point(1, 1));
            }
            catch (Exception e)
            {
                error = e;
            }
        }

        var other = new Thread(Read);
        other.Start();
        Read();
        other.Join();

        Assert.Null(error);
        Assert.Equal(0, operation.DisposeCount);
        recording.Dispose();
        Assert.Equal(1, operation.DisposeCount);
    }

    [Fact]
    public void Content_Released_By_Another_Thread_Is_Disposed_On_The_UI_Thread()
    {
        var operation = new CountingOperation();
        var recording = DrawingRecording.Create(_services.Compositor, ctx => ctx.Custom(operation));
        var content = recording.AcquireContent();
        recording.Dispose();

        Exception? error = null;
        var other = new Thread(() => error = Record.Exception(content.Dispose));
        other.Start();
        other.Join();

        Assert.Null(error);
        Assert.Equal(0, operation.DisposeCount);
        _services.RunJobs();
        Assert.Equal(1, operation.DisposeCount);
    }

    [Fact]
    public void Nesting_Recordings_Too_Deeply_Throws()
    {
        var recording = DrawingRecording.Create(_services.Compositor,
            ctx => ctx.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 10, 10)));

        DrawingRecording Nest(DrawingRecording inner) =>
            DrawingRecording.Create(_services.Compositor, ctx => ctx.DrawRecording(inner));

        for (var i = 0; i < RenderDataStream.MaxNestingDepth; i++)
        {
            var inner = recording;
            recording = Nest(inner);
            inner.Dispose();
        }

        Assert.Equal(new Rect(0, 0, 10, 10), recording.Bounds);
        Assert.Throws<InvalidOperationException>(() => Nest(recording));
        recording.Dispose();
    }
}
