using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Avalonia.Headless.UnitTests;

public class HeadlessUnitTestSessionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Session_Should_Support_Immediate_Disposal(bool asynchronously)
    {
        for (var i = 0; i < 10000; ++i)
        {
            var session = HeadlessUnitTestSession.StartNew(typeof(TestApplication));
            if (asynchronously)
                await session.DisposeAsync();
            else
                session.Dispose();
        }
    }

    [Fact]
    public void StartNew_Should_Use_BuildAvaloniaApp_Of_Entry_Point()
    {
        CountingApplication.BuildCount = 0;

        using var session = HeadlessUnitTestSession.StartNew(typeof(CountingApplication));

        Assert.Equal(1, CountingApplication.BuildCount);
    }

    [Theory]
    [InlineData(AvaloniaTestIsolationLevel.PerTest)]
    [InlineData(AvaloniaTestIsolationLevel.PerAssembly)]
    public async Task Dispatch_Should_Report_Cleanup_Exceptions_And_Continue(AvaloniaTestIsolationLevel isolationLevel)
    {
        using var sharedScope = TestSession.ScopeSharedApplication(isolationLevel);
        await using var session = TestSession.Start(isolationLevel);

        const string message = "Thrown by a dispatcher job during cleanup.";
        var poisonedDispatch = session.Dispatch(
            () => Dispatcher.UIThread.Post(() => throw new InvalidOperationException(message)),
            TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await poisonedDispatch.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.Equal(message, exception.Message);

        var result = await session.Dispatch(() => 42, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(42, result);
    }

    private class CountingApplication : Application
    {
        public static int BuildCount;

        public static AppBuilder BuildAvaloniaApp()
        {
            BuildCount++;
            return AppBuilder.Configure<CountingApplication>();
        }
    }

#if PERTEST
    // PerTest only: a shared PerAssembly session keeps its services in the root locator, which other sessions inherit.
    [Test]
    public async Task Sessions_On_Different_Threads_Should_Render_Predefined_TextDecorations()
    {
        await using var first = HeadlessUnitTestSession.StartNew(typeof(TestApplication));
        await using var second = HeadlessUnitTestSession.StartNew(typeof(TestApplication));

        // Both sessions are alive at the same time, so their dispatch loops run on different threads.
        var firstThreadId = await first.Dispatch(RenderUnderlinedText, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));
        var secondThreadId = await second.Dispatch(RenderUnderlinedText, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(secondThreadId, Is.Not.EqualTo(firstThreadId));

        static int RenderUnderlinedText()
        {
            var window = new Window
            {
                Content = new TextBlock { Text = "Hello, World!", TextDecorations = TextDecorations.Underline },
                Width = 100,
                Height = 100
            };

            window.Show();

            AssertHelper.NotNull(window.CaptureRenderedFrame());

            return Environment.CurrentManagedThreadId;
        }
    }
#endif
}
