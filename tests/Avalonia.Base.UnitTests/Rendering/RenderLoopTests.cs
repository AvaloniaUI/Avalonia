using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Rendering;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests.Rendering;

public class RenderLoopTests : ScopedTestBase
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(15);

    [Fact]
    public void Wakeup_After_Timer_Stops_Restarts_Event_Driven_Timer()
    {
        var timer = new TestRenderTimer();
        var loop = RenderLoop.FromTimer(timer);
        var task = new RenderLoopTask();

        loop.Add(task);
        timer.DeliverTick();
        Assert.Null(timer.Tick);

        loop.Wakeup();

        Assert.NotNull(timer.Tick);
        Assert.Equal(2, timer.TimerStarts);
    }

    [Fact]
    public void Wakeup_During_Tick_Keeps_Timer_Running_For_Next_Paced_Tick()
    {
        var timer = new TestRenderTimer();
        var loop = RenderLoop.FromTimer(timer);
        var task = new RenderLoopTask(() => loop.Wakeup());

        loop.Add(task);
        timer.DeliverTick();

        Assert.NotNull(timer.Tick);
        Assert.Equal(1, timer.TimerStarts);

        timer.DeliverTick();
        Assert.Null(timer.Tick);
    }

    [Fact]
    public void Tick_From_Previous_Run_Is_Ignored_After_Restart()
    {
        var timer = new TestRenderTimer(runsInBackground: true);
        var loop = RenderLoop.FromTimer(timer);
        var task = new RenderLoopTask();
        using var captured = new ManualResetEventSlim();
        using var deliver = new ManualResetEventSlim();

        loop.Add(task);
        var lateTick = RunOnWorker(() =>
        {
            var tick = timer.Tick ?? throw new InvalidOperationException("The first run did not start.");
            captured.Set();
            if (!deliver.Wait(s_timeout))
                throw new TimeoutException("The captured callback was not released.");
            tick(TimeSpan.Zero);
        });

        Action<TimeSpan> nextTick;
        try
        {
            Assert.True(captured.Wait(s_timeout, TestContext.Current.CancellationToken),
                "The timer did not capture the first run's callback.");
            WaitForWorker(RunOnWorker(timer.DeliverTick));
            Assert.Null(timer.Tick);
            Assert.Equal(1, task.RenderCount);

            loop.Wakeup();
            nextTick = Assert.IsType<Action<TimeSpan>>(timer.Tick);
        }
        finally
        {
            deliver.Set();
            WaitForWorker(lateTick);
        }

        Assert.Equal(1, task.RenderCount);
        Assert.Same(nextTick, timer.Tick);
        Assert.Equal(2, timer.TimerStarts);
        Assert.Equal(1, timer.TimerStops);

        WaitForWorker(RunOnWorker(timer.DeliverTick));
        Assert.Equal(2, task.RenderCount);
        Assert.Null(timer.Tick);
        Assert.Equal(2, timer.TimerStops);
    }

    [Fact]
    public void Restart_During_Tick_Is_Not_Stopped_By_Previous_Run()
    {
        var timer = new TestRenderTimer(runsInBackground: true);
        var loop = RenderLoop.FromTimer(timer);
        using var rendering = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        var released = false;
        var oldTask = new RenderLoopTask(() =>
        {
            rendering.Set();
            released = finish.Wait(s_timeout);
        });
        var newTask = new RenderLoopTask();
        loop.Add(oldTask);

        var oldTick = RunOnWorker(timer.DeliverTick);
        Action<TimeSpan> nextTick;
        try
        {
            Assert.True(rendering.Wait(s_timeout, TestContext.Current.CancellationToken),
                "The first tick did not enter Render.");
            loop.Remove(oldTask);
            loop.Add(newTask);
            nextTick = Assert.IsType<Action<TimeSpan>>(timer.Tick);
            Assert.Equal(2, timer.TimerStarts);
            Assert.Equal(1, timer.TimerStops);

            // A tick from the new run still cannot overlap the first task's Render.
            WaitForWorker(RunOnWorker(timer.DeliverTick));
            Assert.Equal(0, newTask.RenderCount);
        }
        finally
        {
            finish.Set();
            WaitForWorker(oldTick);
        }

        Assert.True(released, "The first tick timed out inside Render.");
        Assert.Equal(1, oldTask.RenderCount);
        Assert.Same(nextTick, timer.Tick);
        Assert.Equal(1, timer.TimerStops);

        WaitForWorker(RunOnWorker(timer.DeliverTick));
        Assert.Equal(1, newTask.RenderCount);
        Assert.Null(timer.Tick);
        Assert.Equal(2, timer.TimerStops);
    }

    private static Task RunOnWorker(Action action) =>
        Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static void WaitForWorker(Task worker) => worker.WaitAsync(s_timeout).GetAwaiter().GetResult();

    private sealed class TestRenderTimer(bool runsInBackground = false) : IRenderTimer
    {
        private volatile Action<TimeSpan>? _tick;

        public Action<TimeSpan>? Tick
        {
            get => _tick;
            set
            {
                if (value is null)
                    TimerStops++;
                else
                    TimerStarts++;
                _tick = value;
            }
        }

        public bool RunsInBackground => runsInBackground;
        public int TimerStarts { get; private set; }
        public int TimerStops { get; private set; }

        public void DeliverTick() =>
            (_tick ?? throw new InvalidOperationException("Expected an active run."))(TimeSpan.Zero);
    }

    private sealed class RenderLoopTask : IRenderLoopTask
    {
        private Action? _onFirstRender;
        private int _renderCount;

        public RenderLoopTask(Action? onFirstRender = null)
        {
            _onFirstRender = onFirstRender;
        }

        public bool Render()
        {
            Interlocked.Increment(ref _renderCount);
            var callback = _onFirstRender;
            _onFirstRender = null;
            callback?.Invoke();
            return false;
        }

        public int RenderCount => Volatile.Read(ref _renderCount);
    }
}
