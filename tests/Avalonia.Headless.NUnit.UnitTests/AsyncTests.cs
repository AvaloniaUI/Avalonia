using System.Threading.Tasks;
using Avalonia.Threading;

namespace Avalonia.Headless.NUnit.UnitTests;

public class AsyncTests
{
    [AvaloniaTest]
    public async Task Async_Test_Should_Continue_On_Dispatcher_Thread()
    {
        var app = Application.Current;

        await Task.Delay(10);

        Dispatcher.UIThread.VerifyAccess();
        Assert.That(Application.Current, Is.SameAs(app));
    }

    [AvaloniaTheory, TestCase(1), TestCase(10)]
    public async Task Async_Theory_Should_Continue_On_Dispatcher_Thread(int delay)
    {
        var app = Application.Current;

        await Task.Delay(delay);

        Dispatcher.UIThread.VerifyAccess();
        Assert.That(Application.Current, Is.SameAs(app));
    }
}
