using System;
using Avalonia.Platform;
using Avalonia.Rendering;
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
    private long _now;

    public CompositorIdleTests()
    {
        _idle.SetupGet(x => x.IdleTimeout).Returns(TimeSpan.FromSeconds(5));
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

        second.IsEnabled = false;
        Drain();
        Advance(timeoutMs - 1);
        Assert.Null(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);

        Advance(1);
        Assert.NotNull(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
        _services.Timer.TriggerTick();
        Assert.Null(_services.Timer.Tick);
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
    public void A_Context_Without_The_Feature_Does_Not_Wake_The_Render_Loop()
    {
        _context.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns((object?)null);
        for (var cycle = 0; cycle < 2; cycle++)
        {
            _services.TopLevel.StopRendering();
            Drain();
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
        _services.Timer.TriggerTick();
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);
    }

    [Fact]
    public void Work_Received_After_The_Timeout_But_Before_The_Tick_Takes_Precedence()
    {
        _services.TopLevel.StopRendering();
        Drain();
        Advance(5000);
        Assert.NotNull(_services.Timer.Tick);
        _services.TopLevel.StartRendering();
        Drain();
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);

        for (var cycle = 1; cycle <= 2; cycle++)
        {
            _services.TopLevel.StopRendering();
            Drain();
            Advance(5000);
            _services.Timer.TriggerTick();
            _idle.Verify(x => x.OnAllTargetsIdle(), Times.Exactly(cycle));
            _services.TopLevel.StartRendering();
            Drain();
        }
    }

    [Fact]
    public void A_Batch_Queued_During_The_Timeout_Tick_Postpones_The_Notification()
    {
        _services.TopLevel.StopRendering();
        Drain();
        Advance(5000);

        // Simulate a submission after this tick has drained the batch queue.
        var batch = new CompositionBatch();
        var queued = false;
        _context.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature)))
            .Returns(() =>
            {
                if (!queued)
                {
                    queued = true;
                    _services.Compositor.Server.EnqueueBatch(batch);
                }
                return _idle.Object;
            });
        _services.Compositor.Server.Render(false);
        Assert.True(queued);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
        Drain();
        Assert.True(batch.Rendered.IsCompletedSuccessfully);
        Advance(5000);
        _services.Timer.TriggerTick();
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Once);
    }

    [Fact]
    public void A_Recreated_Context_Does_Not_Inherit_The_Old_Deadline()
    {
        _services.TopLevel.StopRendering();
        Drain();
        Advance(5000);
        var replacement = new Mock<IPlatformGraphicsContext>();
        replacement.Setup(x => x.TryGetFeature(typeof(IPlatformGraphicsContextIdleFeature))).Returns(_idle.Object);
        _graphics.Setup(x => x.CreateContext()).Returns(replacement.Object);
        _context.SetupGet(x => x.IsLost).Returns(true);
        _services.Timer.TriggerTick();
        _context.Verify(x => x.Dispose(), Times.Once);
        Advance(5000);
        Assert.Null(_services.Timer.Tick);
        _idle.Verify(x => x.OnAllTargetsIdle(), Times.Never);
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
