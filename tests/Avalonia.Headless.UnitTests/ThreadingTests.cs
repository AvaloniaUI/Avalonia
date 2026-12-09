using System;
using System.Linq;
using System.Runtime.CompilerServices;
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
#if NUNIT
    [AvaloniaTest]
#elif XUNIT
    [AvaloniaFact]
#endif
    public void Should_Be_On_Dispatcher_Thread()
    {
        ValidateTestContext();
        Dispatcher.UIThread.VerifyAccess();
    }

#if NUNIT
    [AvaloniaTest, Ignore("This test should always fail, enable to test if it fails")]
#elif XUNIT
    [AvaloniaFact(Skip = "This test should always fail, enable to test if it fails")]
#endif
    public void Should_Fail_Test_On_Delayed_Post_When_FlushDispatcher()
    {
        Dispatcher.UIThread.Post(() => throw new InvalidOperationException(), DispatcherPriority.Default);
    }

#if PERTEST
    // A PerAssembly session keeps its application in the root locator for the whole run:
    // a PerTest session started next to it would reset the dispatcher that application runs on.
#if NUNIT
    [Test]
#elif XUNIT
    [Fact]
#endif
    public async Task Render_Tick_Outside_The_UI_Thread_Does_Not_Create_A_Dispatcher()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestApplication));

#if NUNIT
        var cancellationToken = CancellationToken.None;
#elif XUNIT
        var cancellationToken = TestContext.Current.CancellationToken;
#endif

        await session.Dispatch(() => { }, cancellationToken);

        Dispatcher? dispatcher = null;
        var renderThread = new Thread(() =>
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            dispatcher = Dispatcher.FromThread(Thread.CurrentThread);
        });
        renderThread.Start();
        renderThread.Join();

        AssertHelper.Null(dispatcher);
    }

#if NUNIT
    [Test]
#elif XUNIT
    [Fact]
#endif
    public async Task Render_Thread_Exits_When_The_Application_Shuts_Down()
    {
#if NUNIT
        var cancellationToken = CancellationToken.None;
#elif XUNIT
        var cancellationToken = TestContext.Current.CancellationToken;
#endif

        await using var session = HeadlessUnitTestSession.StartNew(typeof(TestApplication.RenderThreadEntryPoint));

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

        AssertHelper.NotSame(Thread.CurrentThread, renderThread);
        AssertHelper.True(renderThread.Join(TimeSpan.FromSeconds(10)), "The render thread should have exited");
    }
#endif

#if NUNIT
    [AvaloniaTheory, TestCase(1), TestCase(10), TestCase(100)]
#elif XUNIT
    [AvaloniaTheory, InlineData(1), InlineData(10), InlineData(100)]
#endif
    public async Task DispatcherTimer_Works_On_The_Same_Thread(int interval)
    {
        AssertHelper.NotNull(SynchronizationContext.Current);
        ValidateTestContext();
        var currentThread = Thread.CurrentThread;

        await Task.Delay(100);

        ValidateTestContext();
        AssertHelper.Same(currentThread, Thread.CurrentThread);

        var tcs = new TaskCompletionSource();

        DispatcherTimer.RunOnce(() =>
        {
            try
            {
                ValidateTestContext();
                AssertHelper.Same(currentThread, Thread.CurrentThread);
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        }, TimeSpan.FromTicks(interval));

        await tcs.Task;
    }

    private void ValidateTestContext([CallerMemberName] string? runningMethodName = null)
    {
#if NUNIT
        var testName = TestContext.CurrentContext.Test.Name;
        // Test.Name also includes parameters.
        AssertHelper.Equal(testName.Split('(').First(), runningMethodName);
#endif
    }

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
