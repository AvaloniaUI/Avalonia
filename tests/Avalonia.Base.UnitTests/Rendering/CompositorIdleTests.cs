using System;
using System.Threading;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Transport;
using Avalonia.Threading;
using Avalonia.UnitTests;
using Moq;
using Xunit;

namespace Avalonia.Base.UnitTests.Rendering;

public class CompositorIdleTests : CompositorTestsBase
{
    private readonly Mock<IPlatformGraphicsContextIdleFeature> _idle = new();
    private readonly Mock<IPlatformGraphicsContext> _context = new();
    private readonly Mock<IPlatformGraphics> _graphics = new();
    private readonly Mock<IDispatcherImpl> _dispatcher = new();
    private readonly CompositorTestServices _services;
    private readonly AutoResetEvent _notified = new(false);
    private Thread? _callbackThread;
    private long _now;

    public CompositorIdleTests()
    {
        _idle.SetupGet(x => x.IdleTimeout).Returns(TimeSpan.FromSeconds(5));
        _idle.Setup(x => x.OnAllTargetsIdle()).Callback(() =>
        {
            _callbackThread = Thread.CurrentThread;
            _notified.Set();
        });
        _context.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns(_idle.Object);
        _graphics.Setup(x => x.CreateContext()).Returns(_context.Object);
        _services = new CompositorTestServices(graphics: _graphics.Object);
        _dispatcher.SetupGet(x => x.CurrentThreadIsLoopThread).Returns(true);
        _dispatcher.SetupGet(x => x.Now).Returns(() => _now);
        Dispatcher.InitializeUIThreadDispatcher(_dispatcher.Object);
    }

    public override void Dispose()
    {
        _services.Dispose();
        _notified.Dispose();
        base.Dispose();
    }

    [Theory]
    [InlineData(250)]
    [InlineData(5000)]
    public void Only_The_Last_Target_Stopping_Starts_The_Backend_Idle_Timeout(int timeoutMs)
    {
        _idle.SetupGet(x => x.IdleTimeout).Returns(TimeSpan.FromMilliseconds(timeoutMs));
        var second = _services.Compositor.CreateCompositionTarget(() => []);
        second.IsEnabled = true;
        _services.RunJobs();
        _services.TopLevel.StopRendering();
        Drain();
        Advance(6000);
        Assert.Null(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);

        second.IsEnabled = false;
        Drain();
        Advance(timeoutMs - 1);
        Assert.Null(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
        Advance(1);
        WaitForNotification();
        Advance(6000);
        Assert.Null(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);
    }

    [Fact]
    public void Reactivation_During_The_Commit_Grace_Period_Does_Not_Schedule_A_Wakeup()
    {
        _services.TopLevel.StopRendering();
        _services.RunJobs();
        _services.TopLevel.StartRendering();
        Drain();
        Advance(6000);
        Assert.Null(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
    }

    [Fact]
    public void A_Context_Without_The_Feature_Is_Checked_Only_Once_Per_Idle_Period()
    {
        _context.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns((object?)null);
        for (var cycle = 1; cycle <= 2; cycle++)
        {
            _services.TopLevel.StopRendering();
            Drain();
            Assert.False(((IRenderLoopTask)_services.Compositor.Server).Render());
            _context.Verify(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature)), Times.Exactly(cycle));
            Advance(6000);
            Assert.Null(_services.Timer.Tick);
            _services.TopLevel.StartRendering();
            Drain();
        }
    }

    [Fact]
    public void Reopening_And_Offscreen_Work_Restart_The_Idle_Period()
    {
        _services.TopLevel.StopRendering();
        Drain();
        Advance(4900);
        _services.TopLevel.StartRendering();
        Drain();
        Advance(200);
        Assert.Null(_services.Timer.Tick);
        _services.TopLevel.StopRendering();
        Drain();
        Advance(4900);
        _services.Compositor.PostServerJob(() => { });
        Drain();
        Advance(4999);
        Assert.False(((IRenderLoopTask)_services.Compositor.Server).Render());
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
        Advance(1);
        WaitForNotification();
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);
    }

    [Fact]
    public void A_Pending_Reactivation_At_The_Deadline_Takes_Precedence()
    {
        _services.TopLevel.StopRendering();
        Drain();
        _services.TopLevel.StartRendering();
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Assert.NotNull(_services.Timer.Tick);
        Advance(5000);
        Drain();
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);

        for (var cycle = 1; cycle <= 2; cycle++)
        {
            _services.TopLevel.StopRendering();
            Drain();
            Advance(5000);
            WaitForNotification();
            _idle.Verify(x => x.OnAllTargetsIdle(), Times.Exactly(cycle));
            _services.TopLevel.StartRendering();
            Drain();
        }
    }

    [Fact]
    public void A_Queued_Batch_Postpones_The_Notification()
    {
        _services.TopLevel.StopRendering();
        Drain();
        var batch = new CompositionBatch();
        _services.Compositor.Server.EnqueueBatch(batch);
        Advance(5000);
        Drain();
        Assert.True(batch.Rendered.IsCompletedSuccessfully);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
        Advance(5000);
        WaitForNotification();
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);
    }

    [Fact]
    public void An_Idle_Callback_Uses_Only_The_Feature_That_Scheduled_It()
    {
        _services.TopLevel.StopRendering();
        Drain();
        var replacement = new Mock<IPlatformGraphicsContextIdleFeature>();
        replacement.Setup(x => x.OnAllTargetsIdle()).Callback(() => _notified.Set());
        _context.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns(replacement.Object);
        _context.Invocations.Clear();
        Advance(5000);
        Assert.True(_notified.WaitOne(TimeSpan.FromSeconds(5)));
        replacement.Verify(x => x.OnAllTargetsIdle(), Times.Never);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);
        Assert.Empty(_context.Invocations);
    }

    [Fact]
    public void A_Failed_Background_Notification_Does_Not_Prevent_The_Next_Idle_Period()
    {
        using var attempted = new ManualResetEventSlim();
        _idle.Setup(x => x.OnAllTargetsIdle()).Callback(() =>
        {
            if (!attempted.IsSet)
            {
                attempted.Set();
                throw new InvalidOperationException("Idle notification failed");
            }
            _notified.Set();
        });
        _services.TopLevel.StopRendering();
        Drain();
        Advance(5000);
        Assert.True(attempted.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        _services.TopLevel.StartRendering();
        Drain();
        _services.TopLevel.StopRendering();
        Drain();
        Advance(5000);
        Assert.True(_notified.WaitOne(TimeSpan.FromSeconds(5)));
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Exactly(2));
        Assert.Null(_services.Timer.Tick);
    }

    [Fact]
    public void Idle_Notifications_On_A_Shared_Loop_Do_Not_Recreate_A_Lost_Context()
    {
        var otherIdle = new Mock<IPlatformGraphicsContextIdleFeature>();
        otherIdle.SetupGet(x => x.IdleTimeout).Returns(TimeSpan.FromSeconds(10));
        using var otherNotified = new ManualResetEventSlim();
        otherIdle.Setup(x => x.OnAllTargetsIdle()).Callback(() => otherNotified.Set());
        var otherContext = new Mock<IPlatformGraphicsContext>();
        otherContext.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns(otherIdle.Object);
        var otherGraphics = new Mock<IPlatformGraphics>();
        otherGraphics.Setup(x => x.CreateContext()).Returns(otherContext.Object);
        var other = new Compositor(_services.Compositor.Loop, otherGraphics.Object, true,
            new DispatcherCompositorScheduler(), true, Dispatcher.UIThread);
        var target = other.CreateCompositionTarget(() => []);
        target.IsEnabled = true;
        _services.RunJobs();
        target.IsEnabled = false;
        _services.TopLevel.StopRendering();
        Drain();
        _context.SetupGet(x => x.IsLost).Returns(true);
        var replacement = new Mock<IPlatformGraphicsContext>();
        replacement.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns(_idle.Object);
        _graphics.Setup(x => x.CreateContext()).Returns(replacement.Object);

        Advance(5000);
        WaitForNotification();
        Assert.False(otherNotified.IsSet);
        Advance(5000);
        Assert.True(otherNotified.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Null(_services.Timer.Tick);
        _graphics.Verify(x => x.CreateContext(), Times.Once);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);

        _services.TopLevel.StartRendering();
        Drain();
        _graphics.Verify(x => x.CreateContext(), Times.Exactly(2));
        _context.Verify(x => x.Dispose(), Times.Once);
        _services.TopLevel.StopRendering();
        Drain();
        Advance(4999);
        Assert.Null(_services.Timer.Tick);
        Advance(1);
        WaitForNotification();
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Exactly(2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Job_At_The_Deadline_Recreates_The_Context_Without_Inheriting_The_Deadline(bool postTarget)
    {
        _services.TopLevel.StopRendering();
        Drain();
        var replacement = new Mock<IPlatformGraphicsContext>();
        replacement.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns(_idle.Object);
        _graphics.Setup(x => x.CreateContext()).Returns(replacement.Object);
        _context.SetupGet(x => x.IsLost).Returns(true);
        IPlatformGraphicsContext? duringJob = null;
        var compositor = _services.Compositor;
        compositor.PostServerJob(() => duringJob = compositor.Server.RenderInterface.GpuContext, postTarget);
        Dispatcher.UIThread.RunJobs(null, TestContext.Current.CancellationToken);
        Advance(5000);
        Drain();
        Assert.Same(replacement.Object, duringJob);
        _context.Verify(x => x.Dispose(), Times.Once);
        Advance(5000);
        Assert.Null(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
    }

    private void WaitForNotification()
    {
        Assert.True(_notified.WaitOne(TimeSpan.FromSeconds(5)));
        Assert.NotSame(Thread.CurrentThread, _callbackThread);
        Assert.True(_callbackThread!.IsThreadPoolThread);
        Assert.Null(_services.Timer.Tick);
    }

    private void Advance(int milliseconds)
    {
        _now += milliseconds;
        _dispatcher.Raise(x => x.Timer += null, Array.Empty<object>());
        Dispatcher.UIThread.RunJobs();
    }

    private void Drain()
    {
        _services.RunJobs();
        for (var i = 0; i < 100 && _services.Timer.Tick != null; i++)
            _services.Timer.TriggerTick();
        Assert.Null(_services.Timer.Tick);
    }
}
