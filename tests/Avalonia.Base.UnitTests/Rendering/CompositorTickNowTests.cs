using System;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests.Rendering;

public class CompositorTickNowTests : ScopedTestBase
{
    [Fact]
    public void Batch_After_Tick_Without_Batches_Should_Tick_Now()
    {
        var timer = new TickNowTimer();
        var compositor = new Compositor(RenderLoop.FromTimer(timer), null);
        timer.TriggerTick();

        compositor.Commit();

        Assert.Equal(1, timer.TickNowCount);
    }

    [Fact]
    public void Batch_After_Tick_With_Batches_Should_Wait_For_Next_Tick()
    {
        var timer = new TickNowTimer();
        var compositor = new Compositor(RenderLoop.FromTimer(timer), null);
        compositor.Commit();
        timer.TriggerTick();
        var tickNowCount = timer.TickNowCount;

        compositor.Commit();

        Assert.Equal(tickNowCount, timer.TickNowCount);
    }

    private class TickNowTimer : CompositorTestServices.ManualRenderTimer, IRenderTimerWithTickNow
    {
        public int TickNowCount { get; private set; }

        public void TickNow() => TickNowCount++;
    }
}
