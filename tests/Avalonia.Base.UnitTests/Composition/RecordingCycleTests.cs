using System;
using System.Collections.Generic;
using System.Threading;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Composition;

public class RecordingCycleTests : ScopedTestBase
{
    private static readonly Rect s_rect = new(0, 0, 10, 10);
    private readonly CompositorTestServices _services;

    public RecordingCycleTests()
    {
        _services = new CompositorTestServices();
    }

    public override void Dispose()
    {
        _services.Dispose();
        base.Dispose();
    }

    public enum Link { Brush, Pen, NestedRecording }

    // Creates a recording that is painted with a brush showing the recording itself.
    private DrawingRecording CreateCycle(Link link)
    {
        var brush = new DrawingRecordingBrush();
        var pen = new Pen(Brushes.Black, 2);
        var recording = DrawingRecording.Create(_services.Compositor, ctx =>
            ctx.DrawRectangle(link == Link.Pen ? null : brush, link == Link.Pen ? pen : null, s_rect));

        switch (link)
        {
            case Link.Brush:
                brush.Recording = recording;
                break;
            case Link.Pen:
                pen.Brush = new DrawingRecordingBrush(recording);
                break;
            case Link.NestedRecording:
                brush.Recording = DrawingRecording.Create(_services.Compositor, ctx =>
                {
                    ctx.DrawRectangle(Brushes.Red, null, s_rect);
                    ctx.DrawRecording(recording);
                });
                break;
        }

        return recording;
    }

    // Paints scene brushes like a rendering backend does, by drawing their content into a new context.
    private static IDrawingContextImpl CreateContext(List<IBrush?> drawn, int depth = 0)
    {
        // Ends an endless replay before the stack overflows, which no test could report.
        Assert.True(depth < 10, "The recording is drawn into itself.");

        var context = new Mock<IDrawingContextImpl>();
        context.SetupProperty(x => x.Transform, Matrix.Identity);
        context.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback<IBrush?, IPen?, RoundedRect, BoxShadows>((brush, pen, _, _) =>
            {
                brush ??= pen?.Brush;
                drawn.Add(brush);
                if (brush is ISceneBrush sceneBrush)
                {
                    using var content = sceneBrush.CreateContent();
                    content?.Render(CreateContext(drawn, depth + 1), null);
                }
                else if (brush is ISceneBrushContent snapshot)
                    snapshot.Render(CreateContext(drawn, depth + 1), null);
            });
        return context.Object;
    }

    private static IDisposable CountWarnings(List<string> warnings) =>
        TestLogSink.Start((level, area, _, message, _) =>
        {
            if (level == LogEventLevel.Warning && area == LogArea.Visual)
                warnings.Add(message);
        });

    [Theory]
    [InlineData(Link.Brush, 1)]
    [InlineData(Link.Pen, 1)]
    [InlineData(Link.NestedRecording, 2)]
    public void Recording_Painted_With_Itself_Is_Drawn_Once_On_The_UI_Thread(Link link, int expected)
    {
        using var recording = CreateCycle(link);
        var warnings = new List<string>();
        using var _ = CountWarnings(warnings);

        // The second pass shows that the first one left no mark behind.
        for (var i = 0; i < 2; i++)
        {
            var drawn = new List<IBrush?>();
            using (var context = new PlatformDrawingContext(CreateContext(drawn), false))
                context.DrawRecording(recording);
            Assert.Equal(expected, drawn.Count);
        }

        Assert.Single(warnings);
    }

    [Theory]
    [InlineData(Link.Brush, 1)]
    [InlineData(Link.Pen, 1)]
    [InlineData(Link.NestedRecording, 2)]
    public void Recording_Painted_With_Itself_Is_Drawn_Once_By_The_Compositor(Link link, int expected)
    {
        using var recording = CreateCycle(link);
        _services.RunJobs();
        var warnings = new List<string>();
        using var _ = CountWarnings(warnings);

        for (var i = 0; i < 2; i++)
        {
            var drawn = new List<IBrush?>();
            recording.RenderData!.Server.Render(CreateContext(drawn));
            Assert.Equal(expected, drawn.Count);
        }

        Assert.Single(warnings);
    }

    [Theory]
    [InlineData(Link.Brush)]
    [InlineData(Link.Pen)]
    [InlineData(Link.NestedRecording)]
    public void Brush_Showing_A_Recording_Painted_With_Itself_Can_Be_Made_Immutable(Link link)
    {
        using var recording = CreateCycle(link);

        var snapshot = Assert.IsAssignableFrom<ISceneBrushContent>(new DrawingRecordingBrush(recording).ToImmutable());

        var drawn = new List<IBrush?>();
        snapshot.Render(CreateContext(drawn), null);
        Assert.NotEmpty(drawn);
    }

    [Fact]
    public void Drawing_Continues_After_A_Recording_Failed_To_Draw()
    {
        using var recording = DrawingRecording.Create(_services.Compositor,
            ctx => ctx.DrawRectangle(Brushes.Red, null, s_rect));
        recording.EnsureRegisteredForSerialization();
        _services.RunJobs();
        var failing = new Mock<IDrawingContextImpl>();
        failing.SetupProperty(x => x.Transform, Matrix.Identity);
        failing.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Throws<InvalidOperationException>();
        var drawn = new List<IBrush?>();

        Assert.Throws<InvalidOperationException>(() => recording.RenderData!.Render(failing.Object, false));
        recording.RenderData!.Render(CreateContext(drawn), false);
        Assert.Throws<InvalidOperationException>(() => recording.RenderData!.Server.Render(failing.Object));
        recording.RenderData!.Server.Render(CreateContext(drawn));

        Assert.Equal(2, drawn.Count);
    }

    [Fact]
    public void Recording_Can_Be_Drawn_By_Another_Thread_While_The_UI_Thread_Draws_It()
    {
        var brush = new ImmutableSolidColorBrush(Colors.Red);
        using var recording = DrawingRecording.Create(_services.Compositor,
            ctx => ctx.DrawRectangle(brush, null, s_rect));
        var drawn = new List<IBrush?>();
        Exception? error = null;
        var outer = new Mock<IDrawingContextImpl>();
        outer.SetupProperty(x => x.Transform, Matrix.Identity);
        outer.Setup(x => x.DrawRectangle(
                It.IsAny<IBrush?>(), It.IsAny<IPen?>(), It.IsAny<RoundedRect>(), It.IsAny<BoxShadows>()))
            .Callback(() =>
            {
                var other = new Thread(() =>
                    error = Record.Exception(() => recording.RenderData!.Render(CreateContext(drawn), false)));
                other.Start();
                other.Join();
            });

        recording.RenderData!.Render(outer.Object, false);

        Assert.Null(error);
        Assert.Single(drawn);
    }
}
