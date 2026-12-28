using System;
using System.Reflection;
using System.Threading;
using Avalonia.Input.Raw;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.UnitTests;
using Avalonia.Wayland.Server;
using Avalonia.Wayland.Server.Persistent;
using Xunit;

namespace Avalonia.Wayland.UnitTests;

public class WaylandWorkerRenderLoopTests
{
    [Fact]
    public void Persistent_Render_Failure_Does_Not_Spin()
    {
        if (!OperatingSystem.IsLinux())
            Assert.Skip("The wakeup fd needs Linux");

        var graphics = new TestGraphics { FailuresLeft = int.MaxValue };
        var worker = CreateWorker(graphics);
        worker.WakeupRenderLoop();

        var end = DateTime.UtcNow.AddMilliseconds(500);
        while (DateTime.UtcNow < end)
        {
            Iterate(worker);
            Thread.Sleep(1);
        }

        // Backing off to 20 Hz allows about 16 attempts in 500 ms; a busy loop makes hundreds
        Assert.InRange(graphics.CreateContextCalls, 2, 40);
    }

    [Fact]
    public void Single_Render_Failure_Is_Retried_At_Once()
    {
        if (!OperatingSystem.IsLinux())
            Assert.Skip("The wakeup fd needs Linux");

        var graphics = new TestGraphics { FailuresLeft = 1 };
        var worker = CreateWorker(graphics);
        worker.WakeupRenderLoop();

        Iterate(worker);
        Assert.Equal(1, graphics.CreateContextCalls);

        Iterate(worker);
        Assert.Equal(2, graphics.CreateContextCalls);
    }

    [Fact]
    public void Successful_Render_Tick_Resets_The_Retry_Backoff()
    {
        if (!OperatingSystem.IsLinux())
            Assert.Skip("The wakeup fd needs Linux");

        using var app = UnitTestApplication.Start(TestServices.MockPlatformRenderInterface);
        var graphics = new TestGraphics { FailuresLeft = 4 };
        var worker = CreateWorker(graphics);
        worker.WakeupRenderLoop();

        // Fail four times, backing off, until the context is created
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (graphics.CreateContextCalls < 5 && DateTime.UtcNow < deadline)
        {
            Iterate(worker);
            Thread.Sleep(1);
        }

        Assert.Equal(5, graphics.CreateContextCalls);

        // A later failure is a first failure again: retried at once
        graphics.FailuresLeft = 2;
        graphics.Reset();
        worker.WakeupRenderLoop();
        Iterate(worker);
        Iterate(worker);
        Assert.Equal(2, graphics.CreateContextCalls);
    }

    private static WaylandWorker CreateWorker(TestGraphics graphics)
    {
        var worker = new WaylandWorker(new NullDispatchQueue());
        worker.PlatformGraphics.Initialize(graphics);
        return worker;
    }

    private static void Iterate(WaylandWorker worker)
    {
        Invoke(worker, "RunQueue");
        Invoke(worker, "TickRenderLoopIfNeeded");
    }

    private static void Invoke(WaylandWorker worker, string name) =>
        typeof(WaylandWorker).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(worker, null);

    private class TestGraphics : WaylandPlatformGraphics.IWaylandGraphics
    {
        public int CreateContextCalls { get; private set; }
        public int FailuresLeft { get; set; }

        public void Reset() => CreateContextCalls = 0;

        public IPlatformGraphicsContext CreateContext()
        {
            CreateContextCalls++;
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("Context creation failed");
            }

            return new StubContext();
        }

        public IPlatformRenderSurface CreateRenderSurface(WSurface surface) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }

    private class StubContext : IPlatformGraphicsContext
    {
        // Lost, so that the next tick creates a context again
        public bool IsLost => true;
        public IDisposable EnsureCurrent() => new NoopDisposable();
        public object? TryGetFeature(Type featureType) => null;

        public void Dispose()
        {
        }

        private class NoopDisposable : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    private class NullDispatchQueue : IRawEventGrouperDispatchQueue
    {
        public void Add(RawInputEventArgs args, Action<RawInputEventArgs> handler)
        {
        }
    }
}
