using System.Threading.Tasks;
using Avalonia.Threading;

namespace Avalonia.Headless.XUnit.UnitTests;

public class AsyncTests
{
    [AvaloniaFact]
    public async Task Async_Fact_Should_Continue_On_Dispatcher_Thread()
    {
        var app = Application.Current;

        await Task.Delay(10, TestContext.Current.CancellationToken);

        Dispatcher.UIThread.VerifyAccess();
        Assert.Same(app, Application.Current);
    }

    [AvaloniaTheory, InlineData(1), InlineData(10)]
    public async Task Async_Theory_Should_Continue_On_Dispatcher_Thread(int delay)
    {
        var app = Application.Current;

        await Task.Delay(delay, TestContext.Current.CancellationToken);

        Dispatcher.UIThread.VerifyAccess();
        Assert.Same(app, Application.Current);
    }
}
