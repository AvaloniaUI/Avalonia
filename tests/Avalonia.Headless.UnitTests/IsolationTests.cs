using System;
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
        // A shared application is set up in the current locator scope and is never torn down,
        // so keep it from leaking into sessions started by other tests.
        using var locatorScope = AvaloniaLocator.EnterScope();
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

    private static (WeakReference<Application>, WeakReference<Dispatcher>) CaptureWeakReferences()
    {
        Assert.IsType<TestApplication>(Application.Current);
        return (new WeakReference<Application>(Application.Current), new WeakReference<Dispatcher>(Dispatcher.UIThread));
    }
}
