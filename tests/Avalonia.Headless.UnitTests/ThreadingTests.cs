using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;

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
}
