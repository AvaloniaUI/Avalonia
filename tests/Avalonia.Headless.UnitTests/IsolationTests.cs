using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace Avalonia.Headless.UnitTests;

public class IsolationTests
{
    [Fact]
    public async Task PerTest_Isolation_Creates_New_Application_And_Dispatcher_For_Each_Dispatch()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = TestSession.Start(AvaloniaTestIsolationLevel.PerTest);

        var (previousAppRef, previousDispatcherRef) = await session.Dispatch(CaptureWeakReferences, ct);

        for (var i = 0; i < 2; i++)
        {
            (previousAppRef, previousDispatcherRef) = await session.Dispatch(() =>
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                Assert.False(previousAppRef.TryGetTarget(out _),
                    "Previous Application instance should have been collected.");
                Assert.False(previousDispatcherRef.TryGetTarget(out _),
                    "Previous Dispatcher instance should have been collected.");

                return CaptureWeakReferences();
            }, ct);
        }
    }

    [Fact]
    public async Task PerAssembly_Isolation_Shares_Application_And_Dispatcher_Between_Dispatches()
    {
        var ct = TestContext.Current.CancellationToken;
        using var sharedScope = TestSession.ScopeSharedApplication(AvaloniaTestIsolationLevel.PerAssembly);
        await using var session = TestSession.Start(AvaloniaTestIsolationLevel.PerAssembly);

        var (firstApp, firstDispatcher) = await session.Dispatch(() => (Application.Current, Dispatcher.UIThread), ct);
        Assert.IsType<TestApplication>(firstApp);

        for (var i = 0; i < 2; i++)
        {
            var (app, dispatcher) = await session.Dispatch(() => (Application.Current, Dispatcher.UIThread), ct);

            Assert.Same(firstApp, app);
            Assert.Same(firstDispatcher, dispatcher);
        }
    }

    [Fact]
    public async Task PerTest_Isolation_Cleanup_Should_Complete_Before_Dispatch_Returns()
    {
        // Regression test for https://github.com/AvaloniaUI/Avalonia/issues/20664.
        // EnsureIsolatedApplication().Dispose() must complete before the dispatch task resolves.
        // Otherwise, code continuing after the dispatch still sees the headless dispatcher and application.
        // Dispatcher.FromThread is used instead of Dispatcher.UIThread, which would create
        // a new UI dispatcher on this thread and leak it into the following tests.
        var ct = TestContext.Current.CancellationToken;
        await using var session = TestSession.Start(AvaloniaTestIsolationLevel.PerTest);

        var sessionThread = await session.Dispatch(() => Thread.CurrentThread, ct);

        Assert.Null(Dispatcher.FromThread(sessionThread));
        Assert.Null(Application.Current);
    }

    private static (WeakReference<Application>, WeakReference<Dispatcher>) CaptureWeakReferences()
    {
        Assert.IsType<TestApplication>(Application.Current);
        return (new WeakReference<Application>(Application.Current), new WeakReference<Dispatcher>(Dispatcher.UIThread));
    }
}
