using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Threading;

#nullable enable

namespace Avalonia.Headless.UnitTests;

public class ThreadingTests
{
    [Fact]
    public Task Dispatch_Runs_On_Dispatcher_Thread() => TestSession.Run(() =>
    {
        Dispatcher.UIThread.VerifyAccess();
    });

    [Fact]
    public async Task Dispatches_Run_On_The_Same_Session_Thread()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = TestSession.Start();

        var first = await session.Dispatch(() => Thread.CurrentThread, ct);
        var second = await session.Dispatch(() => Thread.CurrentThread, ct);

        Assert.Same(first, second);
    }

    [Fact]
    public Task Session_Thread_Is_Not_A_Thread_Pool_Thread() => TestSession.Run(() =>
    {
        Assert.False(Thread.CurrentThread.IsThreadPoolThread);
    });

    [Fact]
    public async Task Render_Tick_Outside_The_UI_Thread_Does_Not_Create_A_Dispatcher()
    {
        await using var session = TestSession.Start();

        await session.Dispatch(() => { }, TestContext.Current.CancellationToken);

        Dispatcher? dispatcher = null;
        var renderThread = new Thread(() =>
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            dispatcher = Dispatcher.FromThread(Thread.CurrentThread);
        });
        renderThread.Start();
        renderThread.Join();

        Assert.Null(dispatcher);
    }

    [Fact]
    public async Task Render_Thread_Exits_When_The_Application_Shuts_Down()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var session = TestSession.Start(
            options: TestApplication.Options(o => o.ShouldRenderOnUIThread = false));

        var renderThread = await session.Dispatch(
            async () =>
            {
                var probe = new RenderThreadProbe();
                var window = new Window { Content = probe, Width = 100, Height = 100 };
                window.Show();

                var thread = await probe.RenderThread.Task.WaitAsync(cancellationToken);
                window.Close();
                return thread;
            },
            cancellationToken);

        Assert.NotSame(Thread.CurrentThread, renderThread);
        Assert.True(renderThread.Join(TimeSpan.FromSeconds(10)), "The render thread should have exited");
    }

    [Theory, InlineData(1), InlineData(10), InlineData(100)]
    public Task DispatcherTimer_Works_On_The_Same_Thread(int interval) => TestSession.Run(async () =>
    {
        Assert.NotNull(SynchronizationContext.Current);
        var currentThread = Thread.CurrentThread;

        await Task.Delay(100);

        Assert.Same(currentThread, Thread.CurrentThread);

        var tcs = new TaskCompletionSource();

        DispatcherTimer.RunOnce(() =>
        {
            try
            {
                Assert.Same(currentThread, Thread.CurrentThread);
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        }, TimeSpan.FromTicks(interval));

        await tcs.Task;
    });

    private sealed class RenderThreadProbe : Control
    {
        public TaskCompletionSource<Thread> RenderThread { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Render(DrawingContext context)
            => context.Custom(new Operation(RenderThread, new Rect(Bounds.Size)));

        private sealed class Operation(TaskCompletionSource<Thread> renderThread, Rect bounds) : ICustomDrawOperation
        {
            public Rect Bounds
                => bounds;

            public bool HitTest(Point p)
                => false;

            public void Render(ImmediateDrawingContext context)
                => renderThread.TrySetResult(Thread.CurrentThread);

            public bool Equals(ICustomDrawOperation? other)
                => ReferenceEquals(this, other);

            public void Dispose()
            {
            }
        }
    }
}
